using Microsoft.EntityFrameworkCore;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

/// <summary>
/// P0-3 双保险：Gateway 隧道关闭回调之外，再按租约回收「心跳停止」的会话。
/// 浏览器进程被杀、网络闪断或 Gateway 自身崩溃时，LastSeenAt 会停止更新，
/// 超过 90 秒即把会话置为 LoggedOff，避免占用 MaxSessions 配额。
/// </summary>
public sealed class SessionLeaseMonitor : BackgroundService
{
    private static readonly TimeSpan ScanInterval = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LeaseTimeout = TimeSpan.FromSeconds(90);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SessionLeaseMonitor> _logger;

    public SessionLeaseMonitor(IServiceScopeFactory scopeFactory, ILogger<SessionLeaseMonitor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(ScanInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await ReclaimStaleSessionsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Session lease reclaim failed");
            }
        }
    }

    /// <summary>扫描并回收租约超时的 Active/Disconnected 会话，返回回收数量。</summary>
    public async Task<int> ReclaimStaleSessionsAsync(CancellationToken ct = default)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cutoff = DateTime.UtcNow - LeaseTimeout;
        var stale = await db.Sessions
            .Where(s => (s.State == "Active" || s.State == "Disconnected")
                        && (s.LastSeenAt ?? s.ConnectedAt) < cutoff)
            .ToListAsync(ct);

        if (stale.Count == 0) return 0;

        var now = DateTime.UtcNow;
        foreach (var session in stale)
        {
            session.State = "LoggedOff";
            session.DisconnectedAt = now;
        }

        await db.SaveChangesAsync(ct);
        _logger.LogWarning("Reclaimed {Count} stale sessions (lease timeout {Timeout})",
            stale.Count, LeaseTimeout);
        return stale.Count;
    }
}
