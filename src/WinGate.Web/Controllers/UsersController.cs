using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class UsersController : ControllerBase
{
    private readonly UserService _users;
    private readonly AuditService _audit;

    public UsersController(UserService users, AuditService audit)
    {
        _users = users;
        _audit = audit;
    }

    private Guid CurrentUserId => Guid.Parse(
        User.FindFirstValue(ClaimTypes.NameIdentifier)!);

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var users = await _users.GetAllAsync();
        return Ok(users);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var user = await _users.GetByIdAsync(id);
        if (user is null) return NotFound();
        return Ok(user);
    }

    [HttpPut("{id:guid}/role")]
    public async Task<IActionResult> SetRole(Guid id, [FromBody] UpdateUserRoleRequest req)
    {
        // 防止管理员把自己降级为普通用户，导致系统再无管理员可恢复（死锁）。
        if (id == CurrentUserId && req.Role != "Admin")
            return BadRequest(new { error = "不能降低自己的管理员角色" });

        var ok = await _users.SetRoleAsync(id, req.Role);
        if (!ok) return BadRequest(new { error = "Invalid user or role" });
        await _audit.LogAsync("User.RoleChange", $"User {id} role changed to '{req.Role}'");
        return Ok(new { message = "Role updated" });
    }

    [HttpPut("{id:guid}/active")]
    public async Task<IActionResult> SetActive(Guid id, [FromBody] UpdateUserActiveRequest req)
    {
        // 防止管理员把自己禁用，导致自己被锁在系统外。
        if (id == CurrentUserId && !req.IsActive)
            return BadRequest(new { error = "不能禁用自己的账户" });

        var ok = await _users.SetActiveAsync(id, req.IsActive);
        if (!ok) return NotFound();
        await _audit.LogAsync("User.StatusChange", $"User {id} active={(req.IsActive ? "enabled" : "disabled")}");
        return Ok(new { message = "Status updated" });
    }

    [HttpPut("{id:guid}/max-sessions")]
    public async Task<IActionResult> SetMaxSessions(Guid id, [FromBody] UpdateUserSessionsRequest req)
    {
        var ok = await _users.SetMaxSessionsAsync(id, req.MaxSessions);
        if (!ok) return NotFound();
        await _audit.LogAsync("User.ConfigChange", $"User {id} max sessions set to {req.MaxSessions}");
        return Ok(new { message = "Max sessions updated" });
    }

    [HttpPost("{id:guid}/reset-password")]
    public async Task<IActionResult> ResetPassword(Guid id, [FromBody] ResetPasswordRequest req)
    {
        var strengthError = AuthService.ValidatePasswordStrength(req.NewPassword);
        if (strengthError != null)
            return BadRequest(new { error = strengthError });

        var ok = await _users.ResetPasswordAsync(id, req.NewPassword);
        if (!ok) return NotFound();
        await _audit.LogAsync("User.PasswordReset", $"Password reset for user {id}");
        return Ok(new { message = "Password reset" });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        // 防止管理员删除自己，造成数据不一致与审计链断裂。
        if (id == CurrentUserId)
            return BadRequest(new { error = "不能删除自己的账户" });

        var ok = await _users.DeleteAsync(id);
        if (!ok) return BadRequest(new { error = "Cannot delete — user has active sessions" });
        await _audit.LogAsync("User.Delete", $"User {id} deleted");
        return Ok(new { message = "User deleted" });
    }
}
