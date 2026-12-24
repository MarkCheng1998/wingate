using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

/// <summary>
/// 服务间内部端点：Gateway 在隧道关闭/心跳时回调。
/// 不复用用户登录 JWT（Gateway 没有用户上下文），改用 X-Internal-ApiKey 共享密钥；
/// 未配置密钥时全部拒绝，避免默认开放。
/// </summary>
[ApiController]
[Route("api/internal/sessions")]
[AllowAnonymous]
public class InternalSessionsController : ControllerBase
{
    private readonly SessionService _sessions;
    private readonly IConfiguration _config;

    public InternalSessionsController(SessionService sessions, IConfiguration config)
    {
        _sessions = sessions;
        _config = config;
    }

    private bool IsAuthorized()
    {
        var expected = _config["Gateway:InternalApiKey"];
        if (string.IsNullOrWhiteSpace(expected)) return false;
        var provided = Request.Headers["X-Internal-ApiKey"].ToString();
        return string.Equals(provided, expected, StringComparison.Ordinal);
    }

    [HttpPost("end")]
    public async Task<IActionResult> End([FromBody] InternalEndRequest request)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "invalid internal api key" });
        if (request.SessionId == Guid.Empty) return BadRequest(new { error = "sessionId is required" });

        var ok = await _sessions.EndSessionInternalAsync(
            request.SessionId,
            request.Reason ?? "gateway-close",
            request.BytesSent,
            request.BytesReceived);
        return ok ? Ok(new { message = "session closed" }) : NotFound(new { error = "session not found" });
    }

    [HttpPost("heartbeat")]
    public async Task<IActionResult> Heartbeat([FromBody] InternalHeartbeatRequest request)
    {
        if (!IsAuthorized()) return Unauthorized(new { error = "invalid internal api key" });
        if (request.SessionId == Guid.Empty) return BadRequest(new { error = "sessionId is required" });

        var ok = await _sessions.TouchSessionAsync(
            request.SessionId,
            request.BytesSent,
            request.BytesReceived);
        return ok ? Ok(new { message = "heartbeat accepted" }) : NotFound(new { error = "session not found" });
    }
}

public record InternalEndRequest(
    Guid SessionId,
    string? Reason,
    long? BytesSent = null,
    long? BytesReceived = null);
public record InternalHeartbeatRequest(
    Guid SessionId,
    long? BytesSent = null,
    long? BytesReceived = null);
