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

    [HttpDelete("{sessionId}")]
    public async Task<IActionResult> EndSession(Guid sessionId)
    {
        var result = await _sessions.EndSessionAsync(sessionId);
        if (!result) return NotFound();

        await _audit.LogAsync("Session.End", $"Session {sessionId} ended by user");
        return Ok(new { message = "Session ended" });
    }
}
