using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

/// <summary>
/// 当前用户的最近活动通知。复用审计日志，但强制按当前用户过滤，
/// 普通用户无需 Admin 权限即可查看与自己相关的事件。
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize]
public class NotificationsController : ControllerBase
{
    private readonly AuditService _audit;

    public NotificationsController(AuditService audit) => _audit = audit;

    [HttpGet]
    public async Task<IActionResult> GetRecent([FromQuery] int count = 5)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        count = Math.Clamp(count, 1, 20);

        var (items, _) = await _audit.QueryAsync(page: 1, pageSize: count, userId: userId);

        return Ok(new
        {
            items = items.Select(i => new
            {
                i.Id,
                i.Event,
                i.Details,
                i.IsSuccessful,
                i.Timestamp
            })
        });
    }
}
