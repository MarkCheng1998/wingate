using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class SessionsController : ControllerBase
{
    private readonly SessionService _sessions;
    private readonly AuditService _audit;

    public SessionsController(SessionService sessions, AuditService audit)
    {
        _sessions = sessions;
        _audit = audit;
    }

    private Guid UserId => Guid.Parse(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetSessions()
    {
        var sessions = await _sessions.GetUserSessionsAsync(UserId);
        return Ok(sessions);
    }

    [HttpGet("all")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetAllSessions()
    {
        var sessions = await _sessions.GetAllActiveSessionsAsync();
        return Ok(sessions);
    }

    /// <summary>P0-2：管理员历史会话（已结束），与普通用户活跃列表分离。</summary>
    [HttpGet("history")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> GetHistory([FromQuery] int take = 200)
    {
        return Ok(await _sessions.GetSessionHistoryAsync(take));
    }

    [HttpDelete("{sessionId}")]
    public async Task<IActionResult> EndSession(Guid sessionId)
    {
        // 归属校验下沉到 Service：普通用户只能结束自己的会话，管理员可结束任意会话。
        var isAdmin = User.IsInRole("Admin");
        var result = await _sessions.EndSessionAsync(sessionId, UserId, isAdmin);
        if (!result.Found) return NotFound(new { error = result.Message });

        await _audit.LogAsync(
            "Session.End",
            $"Session {sessionId} ended by user {UserId} (admin={isAdmin}); " +
            $"wmi={result.WmiLogoffSucceeded}, gateway={result.GatewayCloseRequested}");
        return Ok(new
        {
            message = result.Message,
            wmiLogoffSucceeded = result.WmiLogoffSucceeded,
            gatewayCloseRequested = result.GatewayCloseRequested
        });
    }
}
