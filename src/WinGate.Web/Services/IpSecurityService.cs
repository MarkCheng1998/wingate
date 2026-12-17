using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class IpSecurityService
{
    private readonly AppDbContext _db;
    private readonly int _maxFailedAttempts;
    private readonly int _autoBlockMinutes;
    private readonly int _failedAttemptWindowMinutes;

    public IpSecurityService(AppDbContext db, IConfiguration config)
    {
        _db = db;
        _maxFailedAttempts = config.GetValue("Security:MaxFailedAttemptsPerIp", 20);
        _autoBlockMinutes = config.GetValue("Security:AutoBlockMinutes", 60);
        _failedAttemptWindowMinutes = config.GetValue("Security:FailedAttemptWindowMinutes", 15);
    }

    public async Task<bool> IsBlockedAsync(string ipAddress)
    {
        var cutoff = DateTime.UtcNow;
        return await _db.IpBlacklists.AnyAsync(b =>
            b.IpAddress == ipAddress &&
            (b.ExpiresAt == null || b.ExpiresAt > cutoff));
    }

    public async Task RecordAttemptAsync(string ipAddress, string? username, bool isSuccessful)
    {
        _db.IpLoginAttempts.Add(new IpLoginAttempt
        {
            IpAddress = ipAddress,
            Username = username,
            IsSuccessful = isSuccessful,
            Timestamp = DateTime.UtcNow
        });

        var now = DateTime.UtcNow;
        await _db.IpBlacklists
            .Where(b => b.IpAddress == ipAddress && b.ExpiresAt != null && b.ExpiresAt <= now)
            .ExecuteDeleteAsync();

        await _db.SaveChangesAsync();
    }

    public async Task CheckAndAutoBlockAsync(string ipAddress)
    {
        var windowStart = DateTime.UtcNow.AddMinutes(-_failedAttemptWindowMinutes);
        var recentFailures = await _db.IpLoginAttempts
            .CountAsync(a => a.IpAddress == ipAddress
                          && !a.IsSuccessful
                          && a.Timestamp >= windowStart);

        if (recentFailures >= _maxFailedAttempts)
        {
            var existing = await _db.IpBlacklists
                .FirstOrDefaultAsync(b => b.IpAddress == ipAddress);

            if (existing != null)
            {
                existing.ExpiresAt = DateTime.UtcNow.AddMinutes(_autoBlockMinutes);
                existing.FailedAttemptCount = recentFailures;
            }
            else
            {
                _db.IpBlacklists.Add(new IpBlacklist
                {
                    IpAddress = ipAddress,
                    Reason = $"自动封禁：{_autoBlockMinutes} 分钟内失败 {recentFailures} 次",
                    IsAutoBlocked = true,
                    ExpiresAt = DateTime.UtcNow.AddMinutes(_autoBlockMinutes),
                    FailedAttemptCount = recentFailures
                });
            }

            await _db.SaveChangesAsync();
        }
    }

    public async Task<BlacklistEntryResponse> AddToBlacklistAsync(string ipAddress, string? reason, int? durationMinutes)
    {
        var existing = await _db.IpBlacklists
            .FirstOrDefaultAsync(b => b.IpAddress == ipAddress);
        if (existing != null)
        {
            if (durationMinutes.HasValue)
                existing.ExpiresAt = DateTime.UtcNow.AddMinutes(durationMinutes.Value);
            else
                existing.ExpiresAt = null;
            if (reason != null)
                existing.Reason = reason;
            existing.IsAutoBlocked = false;
            await _db.SaveChangesAsync();
            return MapToResponse(existing);
        }

        var entry = new IpBlacklist
        {
            IpAddress = ipAddress,
            Reason = reason,
            IsAutoBlocked = false,
            ExpiresAt = durationMinutes.HasValue
                ? DateTime.UtcNow.AddMinutes(durationMinutes.Value)
                : null
        };
        _db.IpBlacklists.Add(entry);
        await _db.SaveChangesAsync();
        return MapToResponse(entry);
    }

    public async Task<bool> RemoveFromBlacklistAsync(Guid id)
    {
        var entry = await _db.IpBlacklists.FindAsync(id);
        if (entry == null) return false;
        _db.IpBlacklists.Remove(entry);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<List<BlacklistEntryResponse>> GetBlacklistAsync()
    {
        return await _db.IpBlacklists
            .OrderByDescending(b => b.CreatedAt)
            .Select(b => MapToResponse(b))
            .ToListAsync();
    }

    public async Task<IpSecurityStatusResponse> GetIpStatusAsync(string ipAddress)
    {
        var block = await _db.IpBlacklists
            .FirstOrDefaultAsync(b => b.IpAddress == ipAddress
                && (b.ExpiresAt == null || b.ExpiresAt > DateTime.UtcNow));

        var windowStart = DateTime.UtcNow.AddMinutes(-_failedAttemptWindowMinutes);
        var recentFailures = await _db.IpLoginAttempts
            .CountAsync(a => a.IpAddress == ipAddress
                          && !a.IsSuccessful
                          && a.Timestamp >= windowStart);

        return new IpSecurityStatusResponse(
            IsBlocked: block != null,
            RecentFailedAttempts: recentFailures,
            BlockExpiresAt: block?.ExpiresAt
        );
    }

    public async Task CleanupExpiredAsync()
    {
        var now = DateTime.UtcNow;
        await _db.IpBlacklists
            .Where(b => b.ExpiresAt != null && b.ExpiresAt <= now)
            .ExecuteDeleteAsync();

        var oldAttemptsCutoff = DateTime.UtcNow.AddHours(-24);
        await _db.IpLoginAttempts
            .Where(a => a.Timestamp < oldAttemptsCutoff)
            .ExecuteDeleteAsync();
    }

    private static BlacklistEntryResponse MapToResponse(IpBlacklist b) => new(
        b.Id,
        b.IpAddress,
        b.Reason,
        b.IsAutoBlocked,
        b.CreatedAt,
        b.ExpiresAt,
        b.FailedAttemptCount
    );
}
