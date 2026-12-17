using System.Collections.Concurrent;
using System.IdentityModel.Tokens.Jwt;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using WinGate.Gateway;
using WinGate.Shared;

var builder = WebApplication.CreateBuilder(args);

// ── JWT Validation (same key as Web API) ──
// 与 Web API 共用 JwtKeyProvider，避免两个进程密钥不一致导致票据全部 401
var jwtKey = JwtKeyProvider.Resolve(builder.Configuration["Jwt:Key"], builder.Environment.IsProduction());
var jwtIssuer = builder.Configuration["Jwt:Issuer"] ?? "WinGate";
var jwtAudience = builder.Configuration["Jwt:Audience"] ?? "WinGate";
var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey));

// Preferred: short-lived (2 min) gateway-only tickets issued by the Web API.
const string GatewayAudience = "WinGateGateway";
const string PurposeClaim = "purpose";
const string PurposeValue = "gateway-ws";

var ticketParams = new TokenValidationParameters
{
    ValidateIssuer = true,
    ValidateAudience = true,
    ValidateLifetime = true,
    ValidateIssuerSigningKey = true,
    ValidIssuer = jwtIssuer,
    ValidAudience = GatewayAudience,
    IssuerSigningKey = signingKey
};

// Legacy: full-privilege 8h login token. Kept so existing deployments and
// older clients keep working during rollout. New clients send `ticket`.
var legacyTokenParams = new TokenValidationParameters
{
    ValidateIssuer = true,
    ValidateAudience = true,
    ValidateLifetime = true,
    ValidateIssuerSigningKey = true,
    ValidIssuer = jwtIssuer,
    ValidAudience = jwtAudience,
    IssuerSigningKey = signingKey
};

// guacd host (default: localhost:4822)
var guacdHost = builder.Configuration["Guacd:Host"] ?? "localhost";
var guacdPort = int.Parse(builder.Configuration["Guacd:Port"] ?? "4822");

// ── In-memory connection tracker ──
var activeConnections = new ConcurrentDictionary<string, int>();

builder.Services.AddLogging();

var app = builder.Build();

// ⚠️ WebSocket middleware MUST come before routes
app.UseWebSockets(new WebSocketOptions
{
    KeepAliveInterval = TimeSpan.FromSeconds(30)
});

// ── Health Check (includes active connection counts) ──
app.MapGet("/health", () => Results.Ok(new
{
    status = "healthy",
    service = "WinGate Gateway",
    timestamp = DateTime.UtcNow,
    activeConnections = activeConnections.Count,
    totalConnections = activeConnections.Values.Sum()
}));

// ── WebSocket Tunnel ──
app.Map("/gateway/ws", async (HttpContext context) =>
{
    if (!context.WebSockets.IsWebSocketRequest)
    {
        context.Response.StatusCode = 400;
        await context.Response.WriteAsync("WebSocket required");
        return;
    }

    // Prefer a short-lived gateway ticket; fall back to the legacy full token
    // for backward compatibility. A ticket is single-purpose (purpose claim)
    // and scoped to the gateway audience, so it cannot be replayed against the API.
    var ticket = context.Request.Query["ticket"].ToString();
    var legacyToken = context.Request.Query["token"].ToString();
    var logger = app.Logger;

    if (string.IsNullOrEmpty(ticket) && string.IsNullOrEmpty(legacyToken))
    {
        context.Response.StatusCode = 401;
        await context.Response.WriteAsync("Missing ticket or token");
        return;
    }

    ClaimsPrincipal? principal = null;
    var handler = new JwtSecurityTokenHandler();

    if (!string.IsNullOrEmpty(ticket))
    {
        try
        {
            principal = handler.ValidateToken(ticket, ticketParams, out _);
            // Defense in depth: a gateway-audience token must still carry the
            // single-purpose marker; prevents an unrelated token signed with
            // the same key + audience from being accepted.
            if (principal.FindFirstValue(PurposeClaim) != PurposeValue)
                principal = null;
        }
        catch
        {
            principal = null;
        }
    }

    if (principal == null && !string.IsNullOrEmpty(legacyToken))
    {
        try
        {
            principal = handler.ValidateToken(legacyToken, legacyTokenParams, out _);
            logger.LogWarning(
                "Legacy full-privilege token used on gateway WS (query string). Client should migrate to short-lived tickets.");
        }
        catch
        {
            principal = null;
        }
    }

    if (principal == null)
    {
        context.Response.StatusCode = 401;
        await context.Response.WriteAsync("Invalid ticket or token");
        return;
    }

    // Extract user info from token
    var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";
    var maxSessionsClaim = principal.FindFirstValue("maxSessions");
    var maxSessions = int.TryParse(maxSessionsClaim, out var ms) ? ms : 1;

    // ── Session limit check ──
    var currentCount = activeConnections.GetOrAdd(userId, 0);
    if (currentCount >= maxSessions)
    {
        context.Response.StatusCode = 429;
        await context.Response.WriteAsync(
            $"Session limit reached ({currentCount}/{maxSessions}). Close an existing session first.");
        return;
    }

    // Reserve a slot
    activeConnections[userId] = currentCount + 1;

    try
    {
        // Connect to guacd
        TcpClient guacd;
        try
        {
            guacd = new TcpClient();
            await guacd.ConnectAsync(guacdHost, guacdPort);
        }
        catch (Exception ex)
        {
            context.Response.StatusCode = 502;
            await context.Response.WriteAsync($"guacd unreachable: {ex.Message}");
            return;
        }

        // Accept WebSocket
        var ws = await context.WebSockets.AcceptWebSocketAsync();

        var tunnelLogger = app.Services.GetRequiredService<ILogger<GuacTunnel>>();
        var tunnel = new GuacTunnel(ws, guacd, tunnelLogger);
        await tunnel.RunAsync(context.RequestAborted);
    }
    finally
    {
        // Release slot
        activeConnections.AddOrUpdate(userId, 0, (_, count) => Math.Max(0, count - 1));
    }
});

app.Run();
