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

// ── Internal service channel ──
// Web → Gateway: force-close a tunnel by connectionId.
// Gateway → Web: session heartbeat + terminal close callback.
var internalApiKey = builder.Configuration["Internal:ApiKey"] ?? string.Empty;
var webBaseUrl = builder.Configuration["Web:BaseUrl"] ?? "http://localhost:5000";
using var internalHttpClient = new HttpClient();

// ── In-memory trackers ──
var activeConnections = new ConcurrentDictionary<string, int>();
var tunnels = new ConcurrentDictionary<string, GatewayTunnelHandle>(StringComparer.OrdinalIgnoreCase);

// P2-1: single-use gateway tickets. jti is consumed on first WS handshake.
var consumedTickets = new ConcurrentDictionary<string, byte>(StringComparer.Ordinal);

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
    totalConnections = activeConnections.Values.Sum(),
    trackedTunnels = tunnels.Count
}));

// ── Web API → Gateway: force close a live tunnel ──
app.MapPost("/internal/close/{connectionId}", (HttpContext context, string connectionId) =>
{
    if (string.IsNullOrWhiteSpace(internalApiKey) ||
        !string.Equals(context.Request.Headers["X-Internal-ApiKey"].ToString(), internalApiKey, StringComparison.Ordinal))
    {
        return Results.Unauthorized();
    }

    if (!tunnels.TryGetValue(connectionId, out var handle))
        return Results.NotFound(new { error = "tunnel not found or already closed" });

    handle.Cancellation.Cancel();
    app.Logger.LogInformation("Force-closed tunnel {ConnectionId}", connectionId);
    return Results.Ok(new { closed = true });
});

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
    var connectionId = context.Request.Query["connectionId"].ToString();
    var sessionIdRaw = context.Request.Query["sessionId"].ToString();
    Guid? sessionId = Guid.TryParse(sessionIdRaw, out var parsedSessionId) ? parsedSessionId : null;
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
            {
                principal = null;
            }
            else
            {
                // P2-1: consume jti exactly once within the ticket lifetime.
                var jti = principal.FindFirstValue(JwtRegisteredClaimNames.Jti);
                if (string.IsNullOrWhiteSpace(jti) || !consumedTickets.TryAdd(jti, 0))
                {
                    logger.LogWarning("Rejected replayed or jti-less gateway ticket");
                    principal = null;
                }
                else
                {
                    // Ticket TTL is 2 minutes; keep the marker a little longer
                    // so an expired-but-still-valid-signature replay is rejected.
                    _ = Task.Run(async () =>
                    {
                        await Task.Delay(TimeSpan.FromMinutes(3));
                        consumedTickets.TryRemove(jti, out _);
                    });
                }
            }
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
    var maxSessions = int.TryParse(maxSessionsClaim, out var ms) && ms > 0 ? ms : 1;

    // ── Session limit check（原子预留名额，避免并发握手同时通过检查）──
    var reserved = false;
    while (true)
    {
        var currentCount = activeConnections.GetOrAdd(userId, 0);
        if (currentCount >= maxSessions) break;
        if (activeConnections.TryUpdate(userId, currentCount + 1, currentCount))
        {
            reserved = true;
            break;
        }
    }

    if (!reserved)
    {
        var currentCount = activeConnections.GetOrAdd(userId, 0);
        context.Response.StatusCode = 429;
        await context.Response.WriteAsync(
            $"Session limit reached ({currentCount}/{maxSessions}). Close an existing session first.");
        return;
    }

    GatewayTunnelHandle? handle = null;
    CancellationTokenSource? linkedCts = null;
    Task? heartbeatTask = null;
    GuacTunnel? tunnel = null;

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

        linkedCts = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
        if (!string.IsNullOrWhiteSpace(connectionId))
        {
            handle = new GatewayTunnelHandle(userId, sessionId, linkedCts);
            tunnels[connectionId] = handle;
        }

        var tunnelLogger = app.Services.GetRequiredService<ILogger<GuacTunnel>>();
        tunnel = new GuacTunnel(ws, guacd, tunnelLogger, connectionId);

        // P0-3: keep the Web-side session lease alive (and report traffic) while the tunnel runs.
        if (sessionId.HasValue && !string.IsNullOrWhiteSpace(internalApiKey))
        {
            heartbeatTask = HeartbeatLoopAsync(
                internalHttpClient, webBaseUrl, internalApiKey,
                sessionId.Value, tunnel, linkedCts.Token, logger);
        }

        await tunnel.RunAsync(linkedCts.Token);
    }
    finally
    {
        linkedCts?.Cancel();
        if (handle != null && !string.IsNullOrWhiteSpace(connectionId))
            tunnels.TryRemove(connectionId, out _);

        if (heartbeatTask != null)
        {
            try { await heartbeatTask; }
            catch (OperationCanceledException) { }
            catch (Exception ex) { logger.LogDebug(ex, "Session heartbeat task ended"); }
        }

        // P0-3: notify Web so a browser crash / network drop does not leave the
        // session stuck in Active. Fire-and-forget with a bounded timeout keeps
        // the WS close path fast; the lease monitor is the safety net.
        if (sessionId.HasValue && !string.IsNullOrWhiteSpace(internalApiKey))
        {
            _ = NotifySessionClosedAsync(
                internalHttpClient, webBaseUrl, internalApiKey,
                sessionId.Value, "gateway-tunnel-closed",
                tunnel?.BytesToBrowser ?? 0,
                tunnel?.BytesFromBrowser ?? 0,
                logger);
        }

        // Release slot
        activeConnections.AddOrUpdate(userId, 0, (_, count) => Math.Max(0, count - 1));
    }
});

app.Run();

static async Task HeartbeatLoopAsync(
    HttpClient client,
    string webBaseUrl,
    string apiKey,
    Guid sessionId,
    GuacTunnel tunnel,
    CancellationToken ct,
    ILogger logger)
{
    using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
    while (await timer.WaitForNextTickAsync(ct))
    {
        try
        {
            using var request = new HttpRequestMessage(
                HttpMethod.Post,
                $"{webBaseUrl.TrimEnd('/')}/api/internal/sessions/heartbeat");
            request.Headers.Add("X-Internal-ApiKey", apiKey);
            request.Content = new StringContent(
                $"{{\"sessionId\":\"{sessionId}\",\"bytesSent\":{tunnel.BytesToBrowser},\"bytesReceived\":{tunnel.BytesFromBrowser}}}",
                Encoding.UTF8,
                "application/json");
            using var response = await client.SendAsync(request, ct);
            if (!response.IsSuccessStatusCode)
                logger.LogDebug("Session heartbeat {SessionId} returned {Status}", sessionId, response.StatusCode);
        }
        catch (OperationCanceledException) { break; }
        catch (Exception ex)
        {
            logger.LogDebug(ex, "Session heartbeat {SessionId} failed", sessionId);
        }
    }
}

static async Task NotifySessionClosedAsync(
    HttpClient client,
    string webBaseUrl,
    string apiKey,
    Guid sessionId,
    string reason,
    long bytesSent,
    long bytesReceived,
    ILogger logger)
{
    try
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            $"{webBaseUrl.TrimEnd('/')}/api/internal/sessions/end");
        request.Headers.Add("X-Internal-ApiKey", apiKey);
        request.Content = new StringContent(
            $"{{\"sessionId\":\"{sessionId}\",\"reason\":\"{reason}\",\"bytesSent\":{bytesSent},\"bytesReceived\":{bytesReceived}}}",
            Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(request);
        if (!response.IsSuccessStatusCode)
            logger.LogDebug("Session close callback {SessionId} returned {Status}", sessionId, response.StatusCode);
    }
    catch (Exception ex)
    {
        logger.LogDebug(ex, "Session close callback {SessionId} failed", sessionId);
    }
}

/// <summary>A live tunnel handle registered by its browser-facing connectionId.</summary>
public sealed record GatewayTunnelHandle(
    string UserId,
    Guid? SessionId,
    CancellationTokenSource Cancellation);
