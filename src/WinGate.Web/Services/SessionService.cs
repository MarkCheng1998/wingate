using Microsoft.EntityFrameworkCore;
using WinGate.Server;
using WinGate.Shared.Models;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

/// <summary>会话结束结果：区分「状态已落库」与「真实连接是否成功断开通路」。</summary>
public record SessionEndResult(
    bool Found,
    string Message,
    bool WmiLogoffAttempted = false,
    bool WmiLogoffSucceeded = false,
    bool GatewayCloseRequested = false);

public class SessionService
{
    private readonly AppDbContext _db;
    private readonly RdsManager _rds;
    private readonly IHttpClientFactory _http;
    private readonly IConfiguration _config;
    private readonly ILogger<SessionService> _logger;

    public SessionService(
        AppDbContext db,
        RdsManager rds,
        IHttpClientFactory http,
        IConfiguration config,
        ILogger<SessionService> logger)
    {
        _db = db;
        _rds = rds;
        _http = http;
        _config = config;
        _logger = logger;
    }

    /// <summary>
    /// P0-2：普通用户只看到活跃/临时断开的会话，历史会话不再永久堆积在列表里。
    /// </summary>
    public async Task<List<RdsSession>> GetUserSessionsAsync(Guid userId)
    {
        return await _db.Sessions
            .Include(s => s.Server)
            .Include(s => s.PublishedApp)
            .Where(s => s.UserId == userId && (s.State == "Active" || s.State == "Disconnected"))
            .OrderByDescending(s => s.ConnectedAt)
            .ToListAsync();
    }

    public async Task<List<RdsSession>> GetAllActiveSessionsAsync()
    {
        return await _db.Sessions
            .Include(s => s.User)
            .Include(s => s.Server)
            .Where(s => s.State == "Active" || s.State == "Disconnected")
            .OrderByDescending(s => s.ConnectedAt)
            .ToListAsync();
    }

    /// <summary>管理员历史会话查询（只返回已结束记录，避免与活跃列表重复）。</summary>
    public async Task<List<RdsSession>> GetSessionHistoryAsync(int take = 200)
    {
        return await _db.Sessions
            .Include(s => s.User)
            .Include(s => s.Server)
            .Where(s => s.State != "Active" && s.State != "Disconnected")
            .OrderByDescending(s => s.ConnectedAt)
            .Take(Math.Clamp(take, 1, 1000))
            .ToListAsync();
    }

    public async Task<RdsSession?> CreateSessionAsync(Guid userId, int rdsSessionId, string clientIp)
    {
        var session = new RdsSession
        {
            UserId = userId,
            RdsSessionId = rdsSessionId,
            ClientIp = clientIp,
            State = "Active",
            LastSeenAt = DateTime.UtcNow
        };

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return session;
    }

    /// <summary>
    /// 远程桌面连接建档。桌面连接在 guacd 握手前没有真实 RDS 会话 ID，
    /// 因此 RdsSessionId 记为 0；目标服务器与网关 connectionId 写入对应字段，
    /// 供 P0-1 强制关闭与 P1-3 负载聚合使用。
    /// </summary>
    public async Task<RdsSession?> CreateDesktopSessionAsync(
        Guid userId,
        Guid serverId,
        string hostname,
        string clientIp,
        bool printingEnabled,
        string? printerName,
        string? connectionId)
    {
        var session = new RdsSession
        {
            UserId = userId,
            ServerId = serverId,
            RdsSessionId = 0,
            State = "Active",
            ClientIp = clientIp,
            ClientHostname = hostname ?? string.Empty,
            PrintingEnabled = printingEnabled,
            PrinterName = printerName,
            ConnectionId = connectionId,
            LastSeenAt = DateTime.UtcNow
        };

        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();
        return session;
    }

    /// <summary>
    /// 结束会话三层闭环：
    /// 1) 真实 RDS 会话（RdsSessionId &gt; 0）通过 WMI Logoff 注销；
    /// 2) guac 桌面/RemoteApp 隧道通过 Gateway 内部端点强制关闭；
    /// 3) 无论前两步结果如何，数据库状态先落到 LoggedOff，避免状态泄漏。
    /// 任一步失败都会在 Message 中显式暴露，不再静默报成功。
    /// </summary>
    public async Task<SessionEndResult> EndSessionAsync(Guid sessionId, Guid userId, bool isAdmin)
    {
        var session = await _db.Sessions
            .FirstOrDefaultAsync(s => s.Id == sessionId && (isAdmin || s.UserId == userId));
        if (session == null) return new SessionEndResult(false, "会话不存在或无权操作");

        var warnings = new List<string>();

        // ① 真实 RDS 会话：只有带 WMI session id 的记录才需要注销 Windows 会话。
        if (session.RdsSessionId > 0)
        {
            var ok = _rds.LogoffSession(session.RdsSessionId);
            if (!ok)
            {
                warnings.Add("RDS 会话注销失败（可能已退出或权限不足）");
                _logger.LogWarning("RDS logoff failed for session {SessionId}, rds id {RdsId}",
                    session.Id, session.RdsSessionId);
            }
        }

        // ② guac 隧道：桌面/RemoteApp 会话的 RdsSessionId 为 0，
        //    必须让 Gateway 主动关闭 WebSocket+guacd，否则用户连接仍存活。
        var gatewayRequested = await TryCloseGatewayConnectionAsync(session.ConnectionId);
        if (!string.IsNullOrWhiteSpace(session.ConnectionId) && !gatewayRequested)
        {
            warnings.Add("网关连接关闭请求失败（连接可能已断开）");
        }

        // ③ 状态落库
        session.State = "LoggedOff";
        session.DisconnectedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        var message = warnings.Count == 0
            ? "会话已结束，远程连接已断开"
            : "会话状态已结束，但：" + string.Join("；", warnings);

        return new SessionEndResult(
            true, message,
            session.RdsSessionId > 0,
            session.RdsSessionId > 0 && !warnings.Any(w => w.StartsWith("RDS", StringComparison.Ordinal)),
            gatewayRequested);
    }

    /// <summary>
    /// Gateway 隧道关闭时回调：把数据库会话置为终态，覆盖浏览器崩溃/断网场景。
    /// 服务间认证由 InternalSessionsController 的 X-Internal-ApiKey 负责。
    /// </summary>
    public async Task<bool> EndSessionInternalAsync(Guid sessionId, string reason)
    {
        var session = await _db.Sessions.FirstOrDefaultAsync(s => s.Id == sessionId);
        if (session == null) return false;
        if (session.State == "LoggedOff") return true;

        session.State = "LoggedOff";
        session.DisconnectedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _logger.LogInformation("Session {SessionId} closed by gateway ({Reason})", sessionId, reason);
        return true;
    }

    /// <summary>Gateway 心跳：刷新 LastSeenAt，供租约监控判断连接是否仍存活。</summary>
    public async Task<bool> TouchSessionAsync(Guid sessionId)
    {
        var session = await _db.Sessions
            .FirstOrDefaultAsync(s => s.Id == sessionId && (s.State == "Active" || s.State == "Disconnected"));
        if (session == null) return false;

        session.LastSeenAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        return true;
    }

    private async Task<bool> TryCloseGatewayConnectionAsync(string? connectionId)
    {
        if (string.IsNullOrWhiteSpace(connectionId)) return false;

        var apiKey = _config["Gateway:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            _logger.LogWarning("Gateway:InternalApiKey is not configured; cannot force-close tunnel {ConnectionId}", connectionId);
            return false;
        }

        var baseUrl = _config["Gateway:BaseUrl"] ?? "http://localhost:5001";
        try
        {
            using var client = _http.CreateClient();
            using var req = new HttpRequestMessage(
                HttpMethod.Post,
                $"{baseUrl.TrimEnd('/')}/internal/close/{Uri.EscapeDataString(connectionId)}");
            req.Headers.Add("X-Internal-ApiKey", apiKey);
            using var response = await client.SendAsync(req);
            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning("Gateway force-close {ConnectionId} returned {Status}", connectionId, response.StatusCode);
                return false;
            }
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Gateway force-close {ConnectionId} failed", connectionId);
            return false;
        }
    }
}
