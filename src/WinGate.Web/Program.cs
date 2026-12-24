using System.Text;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using WinGate.Shared;
using WinGate.Web.Data;
using WinGate.Web.Services;

var builder = WebApplication.CreateBuilder(args);

// Database — SQLite fallback for standalone deployment, SQL Server when configured
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (!string.IsNullOrEmpty(connectionString))
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlServer(connectionString));
}
else
{
    builder.Services.AddDbContext<AppDbContext>(options =>
        options.UseSqlite("Data Source=wingate.db"));
}

// JWT Auth — 统一从 JwtKeyProvider 解析；生产环境禁止使用公开占位密钥
var jwtKey = JwtKeyProvider.Resolve(builder.Configuration["Jwt:Key"], builder.Environment.IsProduction());
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "WinGate",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "WinGate",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// Services
builder.Services.AddHttpContextAccessor();
// SessionService 用 IHttpClientFactory 调用 Gateway 内部端点强制关闭隧道。
builder.Services.AddHttpClient();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<SessionService>();
builder.Services.AddScoped<WinGate.Server.RdsManager>();
builder.Services.AddScoped<AppService>();
builder.Services.AddScoped<ServerService>();
builder.Services.AddScoped<AuditService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<IpSecurityService>();
builder.Services.AddScoped<FarmService>();
builder.Services.AddSingleton<LoadBalancerService>();
builder.Services.AddScoped<RemoteAppService>();
// OTP 已改为数据库存储（EmailVerificationCodes），发码与校验可跨实例；
// 因此恢复 Scoped 生命周期，与 AppDbContext 保持一致。
builder.Services.AddScoped<EmailService>();
builder.Services.AddSingleton<IConnectionTicketService, ConnectionTicketService>();
builder.Services.AddSingleton<IRemoteAppLaunchCache, RemoteAppLaunchCache>();

// Background services
builder.Services.AddHostedService<ServerHeartbeatMonitor>();
builder.Services.AddHostedService<IpBlacklistCleanupService>();
builder.Services.AddHostedService<SessionLeaseMonitor>();

// Notification service (Feishu webhook)
builder.Services.AddHttpClient<FeishuNotificationService>();

// Metrics
builder.Services.AddSingleton<MetricsService>();

// CORS — 允许的来源改为配置驱动（Cors:AllowedOrigins），默认保留本地开发地址。
// 生产部署应显式设置为实际前端域名，而不是依赖硬编码 localhost。
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
    ?? new[] { "http://localhost:3000", "http://localhost:5173" };
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowFrontend", policy =>
    {
        if (allowedOrigins.Length == 1 && allowedOrigins[0] == "*")
            policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod();
        else
            policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod().AllowCredentials();
    });
});

// Swagger
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo { Title = "WinGate API", Version = "v1" });
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Enter JWT token"
    });
    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

// 实体导航属性（如 RdsSession.PublishedApp ↔ PublishedApp.Sessions）可能形成循环引用，
// 直接序列化会话列表会触发 500；IgnoreCycles 在遇到循环时输出 null。
builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.ReferenceHandler =
        System.Text.Json.Serialization.ReferenceHandler.IgnoreCycles;
});

// ── HTTPS Configuration ──
// 只有一个可信的 HTTPS 判定：证书路径已配置且文件真实存在。
// Kestrel 是否监听 5443、以及是否启用 HSTS/重定向，都以此为准，
// 避免 UseHttps 开关与证书缺失时产生「重定向到未监听端口」的死链。
var httpsCertPath = builder.Configuration["Kestrel:Certificates:Default:Path"];
var httpsConfigured = !string.IsNullOrEmpty(httpsCertPath) && File.Exists(httpsCertPath);
if (builder.Environment.IsProduction() || builder.Configuration.GetValue<bool>("UseHttps"))
{
    builder.WebHost.ConfigureKestrel(options =>
    {
        var certPassword = builder.Configuration["Kestrel:Certificates:Default:Password"];
        if (httpsConfigured)
        {
            options.ListenAnyIP(
                int.Parse(builder.Configuration["Kestrel:HttpPort"] ?? "5000"));
            options.ListenAnyIP(
                int.Parse(builder.Configuration["Kestrel:HttpsPort"] ?? "5443"),
                listenOptions => listenOptions.UseHttps(httpsCertPath!, certPassword));
        }
    });
}

var app = builder.Build();

// Auto-migrate database — 版本化、按 provider 生成正确列类型、失败可见
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    DbMigrationService.Apply(db, app.Logger);
}

// ── HTTPS Security ──
// 与上方 Kestrel 监听条件共用同一个 httpsConfigured，绝不重定向到未监听的端口。
if (httpsConfigured)
{
    if (app.Environment.IsProduction()) app.UseHsts();
    app.UseHttpsRedirection();
}

// Swagger 仅开发环境暴露，避免生产环境枚举全部 API 端点、放大攻击面。
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}
app.UseCors("AllowFrontend");
app.UseMiddleware<WinGate.Web.Middleware.IpBlockMiddleware>();
app.UseAuthentication();
app.UseAuthorization();

// ── Prometheus Metrics ──
// 内部规模数据（用户/会话/应用数、进程资源）只允许管理员读取。
// 如需 Prometheus 抓取，请为监控账号单独分配 Admin 角色或改用带 token 的监控网关。
app.MapGet("/metrics", async (MetricsService metrics) =>
{
    var text = await metrics.GetMetricsAsync();
    return Results.Text(text, "text/plain", Encoding.UTF8);
}).RequireAuthorization(policy => policy.RequireRole("Admin"));

app.MapControllers();

// Serve SPA static files (production: from ClientApp/dist, dev: Vite proxy)
if (!app.Environment.IsDevelopment())
{
    var spaRoot = Path.Combine(app.Environment.ContentRootPath, "ClientApp", "dist");

    // Legacy deploy/setup.ps1 copied the SPA into wwwroot. Keep serving that
    // layout so older installations do not lose their UI after this change.
    if (!Directory.Exists(spaRoot))
    {
        var legacyRoot = Path.Combine(app.Environment.ContentRootPath, "wwwroot");
        if (Directory.Exists(legacyRoot))
        {
            spaRoot = legacyRoot;
        }
    }

    if (Directory.Exists(spaRoot))
    {
        // One provider for all three middlewares — fallback must never point at
        // a different (or non-existent) root than the static file middleware.
        var spaProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(spaRoot);
        app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = spaProvider });
        app.UseStaticFiles(new StaticFileOptions { FileProvider = spaProvider });
        app.MapFallbackToFile("index.html", new StaticFileOptions { FileProvider = spaProvider });
    }
    else
    {
        app.Logger.LogWarning(
            "SPA root not found (looked in ClientApp/dist and wwwroot under {ContentRoot}); API will run without the web UI.",
            app.Environment.ContentRootPath);
    }
}
else
{
    app.MapFallbackToFile("index.html");
}

app.Run();

// Expose Program for integration tests
public partial class Program { }
