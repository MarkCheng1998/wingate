using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

public class AuditService
{
    private readonly AppDbContext _db;
    private readonly IHttpContextAccessor _http;

    public AuditService(AppDbContext db, IHttpContextAccessor http)
    {
        _db = db;
        _http = http;
    }

    /// <summary>
    /// Log an event. Extracts user and IP from the current HTTP context automatically.
    /// </summary>
    public async Task LogAsync(string eventName, string details, bool isSuccessful = true, Guid? userId = null)
    {
        var ip = _http.HttpContext?.Connection?.RemoteIpAddress?.ToString() ?? "unknown";
        var uid = userId ?? GetCurrentUserId();

        var entry = new ConnectionLog
        {
            Id = Guid.NewGuid(),
            UserId = uid,
            Event = eventName,
            Details = details,
            IpAddress = ip,
            IsSuccessful = isSuccessful,
            Timestamp = DateTime.UtcNow
        };

        _db.ConnectionLogs.Add(entry);
        await _db.SaveChangesAsync();
    }

    /// <summary>
    /// Query audit logs with pagination and optional filters.
    /// </summary>
    public async Task<(List<ConnectionLog> Items, int Total)> QueryAsync(
        int page = 1,
        int pageSize = 50,
        string? eventType = null,
        Guid? userId = null,
        DateTime? from = null,
        DateTime? to = null)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 200);

        var query = _db.ConnectionLogs.AsQueryable();

        if (!string.IsNullOrEmpty(eventType))
            query = query.Where(l => l.Event == eventType);

        if (userId.HasValue)
            query = query.Where(l => l.UserId == userId.Value);

        if (from.HasValue)
            query = query.Where(l => l.Timestamp >= from.Value);

        if (to.HasValue)
            query = query.Where(l => l.Timestamp <= to.Value);

        var total = await query.CountAsync();

        var items = await query
            .OrderByDescending(l => l.Timestamp)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return (items, total);
    }

    /// <summary>
    /// Get distinct event types for filtering.
    /// </summary>
    public async Task<List<string>> GetEventTypesAsync()
    {
        return await _db.ConnectionLogs
            .Select(l => l.Event)
            .Distinct()
            .OrderBy(e => e)
            .ToListAsync();
    }

    private Guid? GetCurrentUserId()
    {
        var claim = _http.HttpContext?.User?.FindFirst(
            System.Security.Claims.ClaimTypes.NameIdentifier);
        return claim is not null && Guid.TryParse(claim.Value, out var id) ? id : null;
    }
}
