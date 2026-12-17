using Microsoft.EntityFrameworkCore;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

/// <summary>
/// Background service that periodically checks server heartbeats
/// and marks stale servers as offline.
/// </summary>
public class ServerHeartbeatMonitor : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<ServerHeartbeatMonitor> _logger;

    /// <summary>
    /// Servers without a heartbeat within this timespan are marked offline.
    /// </summary>
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(90);

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(30);

    public ServerHeartbeatMonitor(
        IServiceScopeFactory scopeFactory,
        ILogger<ServerHeartbeatMonitor> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Server heartbeat monitor started (check every {Interval}s, timeout {Timeout}s)",
            (int)CheckInterval.TotalSeconds, (int)HeartbeatTimeout.TotalSeconds);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await CheckHeartbeatsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Heartbeat check failed");
            }

            await Task.Delay(CheckInterval, stoppingToken);
        }
    }

    private async Task CheckHeartbeatsAsync(CancellationToken ct)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var cutoff = DateTime.UtcNow - HeartbeatTimeout;

        // Find servers that are Online but haven't heartbeated recently
        var staleServers = await db.Servers
            .Where(s => s.Status == "Online"
                        && (s.LastHeartbeat == null || s.LastHeartbeat < cutoff))
            .ToListAsync(ct);

        if (staleServers.Count == 0) return;

        foreach (var server in staleServers)
        {
            server.Status = "Offline";
            _logger.LogInformation("Server {Hostname} ({Id}) marked offline — no heartbeat since {LastHb}",
                server.Hostname, server.Id, server.LastHeartbeat);

            // Send Feishu alert
            var notifier = scope.ServiceProvider.GetService<FeishuNotificationService>();
            if (notifier != null)
            {
                _ = notifier.SendAlertAsync(
                    "服务器离线",
                    $"**{server.Hostname}** ({server.IpAddress}:{server.Port}) 已离线。\n最后心跳：{server.LastHeartbeat?.ToString("yyyy-MM-dd HH:mm:ss") ?? "从未"}",
                    AlertLevel.Warning);
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
