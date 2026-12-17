using System.Text;
using Microsoft.EntityFrameworkCore;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

/// <summary>
/// Exposes system metrics in Prometheus text format at /metrics.
/// </summary>
public class MetricsService
{
    private readonly IServiceScopeFactory _scopeFactory;

    public MetricsService(IServiceScopeFactory scopeFactory)
    {
        _scopeFactory = scopeFactory;
    }

    public async Task<string> GetMetricsAsync()
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var totalServers = await db.Servers.CountAsync();
        var onlineServers = await db.Servers.CountAsync(s => s.Status == "Online");
        var totalUsers = await db.Users.CountAsync();
        var totalApps = await db.PublishedApps.CountAsync(a => a.IsEnabled);
        var activeSessions = await db.Sessions.CountAsync(s => s.State == "Active");
        var disconnectedSessions = await db.Sessions.CountAsync(s => s.State == "Disconnected");

        var sb = new StringBuilder();
        sb.AppendLine("# HELP wingate_servers_total Total number of RDS servers");
        sb.AppendLine("# TYPE wingate_servers_total gauge");
        sb.AppendLine($"wingate_servers_total {totalServers}");

        sb.AppendLine("# HELP wingate_servers_online Number of online RDS servers");
        sb.AppendLine("# TYPE wingate_servers_online gauge");
        sb.AppendLine($"wingate_servers_online {onlineServers}");

        sb.AppendLine("# HELP wingate_users_total Total registered users");
        sb.AppendLine("# TYPE wingate_users_total gauge");
        sb.AppendLine($"wingate_users_total {totalUsers}");

        sb.AppendLine("# HELP wingate_apps_enabled Number of enabled published apps");
        sb.AppendLine("# TYPE wingate_apps_enabled gauge");
        sb.AppendLine($"wingate_apps_enabled {totalApps}");

        sb.AppendLine("# HELP wingate_sessions_active Number of active sessions");
        sb.AppendLine("# TYPE wingate_sessions_active gauge");
        sb.AppendLine($"wingate_sessions_active {activeSessions}");

        sb.AppendLine("# HELP wingate_sessions_disconnected Number of disconnected sessions");
        sb.AppendLine("# TYPE wingate_sessions_disconnected gauge");
        sb.AppendLine($"wingate_sessions_disconnected {disconnectedSessions}");

        // Process metrics
        var process = System.Diagnostics.Process.GetCurrentProcess();
        sb.AppendLine("# HELP wingate_process_memory_bytes Memory usage in bytes");
        sb.AppendLine("# TYPE wingate_process_memory_bytes gauge");
        sb.AppendLine($"wingate_process_memory_bytes {process.WorkingSet64}");

        sb.AppendLine("# HELP wingate_process_cpu_seconds Total CPU time in seconds");
        sb.AppendLine("# TYPE wingate_process_cpu_seconds counter");
        sb.AppendLine($"wingate_process_cpu_seconds {process.TotalProcessorTime.TotalSeconds:F2}");

        sb.AppendLine("# HELP wingate_uptime_seconds Process uptime in seconds");
        sb.AppendLine("# TYPE wingate_uptime_seconds gauge");
        sb.AppendLine($"wingate_uptime_seconds {(DateTime.UtcNow - process.StartTime.ToUniversalTime()).TotalSeconds:F0}");

        return sb.ToString();
    }
}
