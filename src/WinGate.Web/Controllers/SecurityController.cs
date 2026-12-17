using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class SecurityController : ControllerBase
{
    private readonly IpSecurityService _ipSecurity;
    private readonly AuditService _audit;

    public SecurityController(IpSecurityService ipSecurity, AuditService audit)
    {
        _ipSecurity = ipSecurity;
        _audit = audit;
    }

    [HttpGet("blacklist")]
    public async Task<IActionResult> GetBlacklist()
    {
        var list = await _ipSecurity.GetBlacklistAsync();
        return Ok(list);
    }

    [HttpPost("blacklist")]
    public async Task<IActionResult> AddToBlacklist([FromBody] AddBlacklistRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.IpAddress))
            return BadRequest(new { error = "IP 地址不能为空" });

        var result = await _ipSecurity.AddToBlacklistAsync(
            request.IpAddress.Trim(),
            request.Reason,
            request.BlockDurationMinutes);

        await _audit.LogAsync("Security.BlacklistAdd", $"已将 {request.IpAddress} 加入黑名单");
        return Ok(result);
    }

    [HttpDelete("blacklist/{id:guid}")]
    public async Task<IActionResult> RemoveFromBlacklist(Guid id)
    {
        var removed = await _ipSecurity.RemoveFromBlacklistAsync(id);
        if (!removed)
            return NotFound();

        await _audit.LogAsync("Security.BlacklistRemove", $"已从黑名单移除条目 {id}");
        return Ok(new { message = "已移除" });
    }

    [HttpGet("ip-status")]
    public async Task<IActionResult> CheckIpStatus([FromQuery] string ip)
    {
        if (string.IsNullOrWhiteSpace(ip))
            return BadRequest(new { error = "IP 地址不能为空" });

        var status = await _ipSecurity.GetIpStatusAsync(ip.Trim());
        return Ok(status);
    }
}
