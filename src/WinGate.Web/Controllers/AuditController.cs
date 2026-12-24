using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class AuditController : ControllerBase
{
    private readonly AuditService _audit;

    public AuditController(AuditService audit) => _audit = audit;

    /// <summary>
    /// Query audit logs with pagination and filters.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Query(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 50,
        [FromQuery] string? eventType = null,
        [FromQuery] Guid? userId = null,
        [FromQuery] DateTime? from = null,
        [FromQuery] DateTime? to = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var (items, total) = await _audit.QueryAsync(
            page, pageSize, eventType, userId, from, to);

        return Ok(new
        {
            items = items.Select(i => new
            {
                i.Id,
                i.UserId,
                i.Event,
                i.Details,
                i.IpAddress,
                i.IsSuccessful,
                i.Timestamp
            }),
            pagination = new
            {
                page,
                pageSize,
                total,
                totalPages = (int)Math.Ceiling((double)total / pageSize)
            }
        });
    }

    /// <summary>
    /// Get distinct event types (for filter dropdowns).
    /// </summary>
    [HttpGet("event-types")]
    public async Task<IActionResult> GetEventTypes()
    {
        var types = await _audit.GetEventTypesAsync();
        return Ok(types);
    }
}
