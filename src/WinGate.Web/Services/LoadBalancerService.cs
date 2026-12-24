using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

public class LoadBalancerService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ConcurrentDictionary<Guid, int> _roundRobinCounters = new();

    public LoadBalancerService(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<RdsServer?> GetBestServerAsync(Guid farmId)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var farm = await db.ServerFarms
            .Include(f => f.Servers)
            .FirstOrDefaultAsync(f => f.Id == farmId && f.IsEnabled);

        if (farm == null) return null;

        var onlineServers = farm.Servers
            .Where(s => s.Status == "Online")
            .ToList();

        if (onlineServers.Count == 0) return null;

        return farm.LoadBalancingMode switch
        {
            "RoundRobin" => PickRoundRobin(farmId, onlineServers),
            "Random" => PickRandom(onlineServers),
            _ => await PickLeastSessionsAsync(db, onlineServers) // default: LeastSessions
        };
    }

    public async Task<RdsServer?> GetBestServerForAppAsync(Guid appId)
    {
        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var app = await db.PublishedApps
            .FirstOrDefaultAsync(a => a.Id == appId && a.IsEnabled);

        if (app == null) return null;

        // If app is pinned to a specific server
        if (app.ServerId.HasValue)
        {
            var pinnedServer = await db.Servers
                .FirstOrDefaultAsync(s => s.Id == app.ServerId.Value && s.Status == "Online");
            if (pinnedServer != null) return pinnedServer;
        }

        // If server has a farm, use farm load balancing
        if (app.ServerId.HasValue)
        {
            var server = await db.Servers
                .FirstOrDefaultAsync(s => s.Id == app.ServerId.Value && s.Status == "Online");
            if (server?.FarmId != null)
                return await GetBestServerAsync(server.FarmId.Value);
        }

        // Fallback: any online server
        return await db.Servers
            .FirstOrDefaultAsync(s => s.Status == "Online");
    }

    /// <summary>
    /// P1-3：负载选路改为按 Sessions 表实时聚合，而不是心跳写入的 CurrentSessions。
    /// 后者在会话异常结束/多实例时可能失真，导致农场负载统计与实际连接脱节。
    /// </summary>
    private static async Task<RdsServer> PickLeastSessionsAsync(AppDbContext db, List<RdsServer> servers)
    {
        var counts = await db.Sessions
            .Where(s => s.ServerId.HasValue && (s.State == "Active" || s.State == "Disconnected"))
            .GroupBy(s => s.ServerId!.Value)
            .Select(g => new { ServerId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ServerId, x => x.Count);

        return servers
            .OrderBy(s => (double)counts.GetValueOrDefault(s.Id) / Math.Max(1, s.MaxSessions * s.Weight))
            .First();
    }

    private RdsServer PickRoundRobin(Guid farmId, List<RdsServer> servers)
    {
        // 先自增再取模：首次调用返回 0（选中 servers[0]），之后严格轮转。
        // 旧写法 AddOrUpdate(farmId, 0, v => v + 1) 首次返回 0、第二次仍返回 1，
        // 实际是「首台被多选中一次」后才开始轮转，属轻微不均。
        var counter = _roundRobinCounters.AddOrUpdate(farmId, 1, (_, v) => v + 1);
        var index = (counter - 1) % servers.Count;
        // Cap counter to prevent overflow
        if (counter > 1_000_000)
            _roundRobinCounters[farmId] = index + 1;
        return servers[index];
    }

    private static RdsServer PickRandom(List<RdsServer> servers)
    {
        return servers[Random.Shared.Next(servers.Count)];
    }
}
