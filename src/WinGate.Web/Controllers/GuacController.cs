using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class GuacController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IConnectionTicketService _tickets;
    private readonly IRemoteAppLaunchCache _launchCache;
    private readonly SessionService _sessions;
    private readonly AppDbContext _db;

    public GuacController(
        IConfiguration config,
        IConnectionTicketService tickets,
        IRemoteAppLaunchCache launchCache,
        SessionService sessions,
        AppDbContext db)
    {
        _config = config;
        _tickets = tickets;
        _launchCache = launchCache;
        _sessions = sessions;
        _db = db;
    }

    private string GatewayWsUrl
    {
        get
        {
            var host = _config["Gateway:Host"] ?? "localhost";
            var port = _config["Gateway:Port"] ?? "5001";
            // Prefer wss when the site is served over HTTPS and Gateway:Host is
            // a public host; dev/proxy setups can override Gateway:Scheme.
            var scheme = (_config["Gateway:Scheme"] ?? "ws").ToLowerInvariant();
            var wsProtocol = scheme == "wss" ? "wss" : "ws";
            return $"{wsProtocol}://{host}:{port}/gateway/ws";
        }
    }

    /// <summary>
    /// Create a Guacamole tunnel connection for a full remote desktop.
    /// Returns the WebSocket URL plus a short-lived ticket for the handshake.
    /// </summary>
    [HttpPost("connect")]
    public async Task<IActionResult> CreateConnection([FromBody] GuacConnectionRequest request)
    {
        // 服务端资源授权：连接目标必须命中已注册服务器，不接受浏览器任意 hostname。
        // 旧客户端可继续传 hostname/ip 作为查询键，但同样必须解析到库内在线节点。
        RdsServer? server = null;
        if (request.ServerId.HasValue)
        {
            server = await _db.Servers.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == request.ServerId.Value);
        }
        else if (!string.IsNullOrWhiteSpace(request.Hostname))
        {
            var target = request.Hostname.Trim();
            server = await _db.Servers.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Hostname == target || s.IpAddress == target);
        }

        if (server is null)
            return BadRequest(new { error = "目标服务器不存在，请从服务器列表中选择" });
        if (!string.Equals(server.Status, "Online", StringComparison.OrdinalIgnoreCase))
            return StatusCode(403, new { error = "目标服务器当前不可用" });

        var connectionId = Guid.NewGuid().ToString("N");
        var maxSessions = await GetEffectiveMaxSessionsAsync();
        if (maxSessions is null)
            return StatusCode(403, new { error = "账户已被禁用" });
        var ticket = _tickets.Issue(CurrentUserId, maxSessions.Value);

        // 桌面连接建档：让仪表盘会话列表 / 结束会话 / 会话指标能看到真实连接。
        // 建档失败不阻断连接本身（监控是旁路能力），仅记录 sessionId 供前端断开时回写状态。
        Guid? sessionId = null;
        if (Guid.TryParse(CurrentUserId, out var userGuid))
        {
            var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var session = await _sessions.CreateDesktopSessionAsync(
                userGuid, server.Id, server.Hostname, clientIp,
                request.EnablePrinting ?? false, request.PrinterName, connectionId);
            sessionId = session?.Id;
        }

        return Ok(new
        {
            connectionId,
            sessionId,
            wsUrl = GatewayWsUrl,
            ticket,
            protocol = "rdp",
            parameters = new
            {
                // 目标地址由服务端下发，浏览器无法改写连接目标
                hostname = server.Hostname,
                port = server.Port,
                username = request.Username ?? "",
                password = request.Password ?? "",
                width = request.Width ?? 1280,
                height = request.Height ?? 720,
                dpi = 96,
                colorDepth = 16,
                disableAudio = false,
                enablePrinting = request.EnablePrinting ?? false,
                enableDrive = false,
                printerName = request.PrinterName ?? "WinGate Printer"
            }
        });
    }

    /// <summary>
    /// Create a Guacamole tunnel connection for a published remote application.
    /// Credentials and the program to launch come from the server-issued
    /// RemoteAppConnectionResponse (via the launch flow), never from browser state.
    /// </summary>
    [HttpPost("connect-app")]
    public async Task<IActionResult> CreateAppConnection([FromBody] GuacAppConnectionRequest request)
    {
        string hostname;
        int port;
        string username;
        string password;
        string program;
        string dir;
        string args;
        Guid? sessionId = null;

        if (!string.IsNullOrWhiteSpace(request.LaunchId))
        {
            // Preferred path: exchange the opaque launch id for credentials that
            // never left the server. Single-use + user-scoped inside the cache.
            var creds = _launchCache.Take(request.LaunchId, CurrentUserId);
            if (creds == null)
                return BadRequest(new { error = "启动凭据无效或已过期，请重新从应用管理页启动" });

            hostname = creds.Hostname;
            port = creds.Port;
            username = creds.Username;
            password = creds.Password;
            program = creds.RemoteAppProgram;
            dir = creds.RemoteAppDir;
            args = creds.RemoteAppArgs;
            sessionId = creds.SessionId;
        }
        else
        {
            // Legacy path kept for older clients that still POST raw fields.
            // 与桌面连接保持一致：目标必须是库内已注册且在线服务器，
            // 不能信任浏览器传入的任意 hostname/port。
            if (string.IsNullOrWhiteSpace(request.Hostname))
                return BadRequest(new { error = "hostname is required" });

            var target = request.Hostname.Trim();
            var server = await _db.Servers.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Hostname == target || s.IpAddress == target);
            if (server is null)
                return BadRequest(new { error = "目标服务器不存在，请从服务器列表中选择" });
            if (!string.Equals(server.Status, "Online", StringComparison.OrdinalIgnoreCase))
                return StatusCode(403, new { error = "目标服务器当前不可用" });

            hostname = server.Hostname;
            port = server.Port;
            username = request.Username ?? "";
            password = request.Password ?? "";
            program = request.RemoteAppProgram ?? "";
            dir = request.RemoteAppDir ?? "";
            args = request.RemoteAppArgs ?? "";
        }

        if (string.IsNullOrWhiteSpace(program))
            return BadRequest(new { error = "remoteAppProgram is required" });

        var connectionId = Guid.NewGuid().ToString("N");
        var maxSessions = await GetEffectiveMaxSessionsAsync();
        if (maxSessions is null)
            return StatusCode(403, new { error = "账户已被禁用" });
        var ticket = _tickets.Issue(CurrentUserId, maxSessions.Value);

        // 把网关连接 id 绑定到 launch 时建档的会话，管理员结束会话时可强制关闭隧道。
        if (sessionId.HasValue)
        {
            var session = await _db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId.Value);
            if (session != null)
            {
                session.ConnectionId = connectionId;
                session.LastSeenAt = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }
        }

        return Ok(new
        {
            connectionId,
            sessionId,
            wsUrl = GatewayWsUrl,
            ticket,
            protocol = "rdp",
            parameters = new
            {
                hostname,
                port,
                username,
                password,
                width = request.Width ?? 1280,
                height = request.Height ?? 720,
                dpi = 96,
                colorDepth = 16,
                disableAudio = true,
                enablePrinting = request.EnablePrinting ?? false,
                enableDrive = false,
                remoteApp = program,
                remoteAppDir = dir,
                remoteAppArgs = args
            }
        });
    }

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";

    /// <summary>
    /// 每次签发网关票据都读取数据库中的最新并发上限，避免管理员修改 MaxSessions 后
    /// 用户仍被登录 JWT 里的旧 claim 限制到重新登录为止。
    /// </summary>
    private async Task<int?> GetEffectiveMaxSessionsAsync()
    {
        if (Guid.TryParse(CurrentUserId, out var userId))
        {
            var user = await _db.Users.AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.IsActive, u.MaxSessions })
                .FirstOrDefaultAsync();
            if (user is null || !user.IsActive) return null;
            return Math.Max(1, user.MaxSessions);
        }

        // 兼容历史 token：用户 id 不是 Guid 时回退到 JWT claim。
        return int.TryParse(User.FindFirstValue("maxSessions"), out var m) && m > 0 ? m : 1;
    }
}

public record GuacConnectionRequest(
    Guid? ServerId = null,
    // 旧客户端传 hostname/ip 仅作为查询键，仍须解析到库内在线服务器
    string? Hostname = null,
    int? Port = null,
    string? Username = null,
    string? Password = null,
    int? Width = null,
    int? Height = null,
    bool? EnablePrinting = null,
    string? PrinterName = null
);

public record GuacAppConnectionRequest(
    string? LaunchId = null,
    string Hostname = "",
    int Port = 3389,
    string Username = "",
    string Password = "",
    string RemoteAppProgram = "",
    string? RemoteAppDir = null,
    string? RemoteAppArgs = null,
    int? Width = null,
    int? Height = null,
    bool? EnablePrinting = null
);
