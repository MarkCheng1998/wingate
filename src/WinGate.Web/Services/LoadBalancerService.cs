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
            _ => PickLeastSessions(onlineServers) // default: LeastSessions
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

    private RdsServer PickLeastSessions(List<RdsServer> servers)
    {
        return servers
            .OrderBy(s => (double)s.CurrentSessions / (s.MaxSessions * s.Weight))
            .First();
    }

    private RdsServer PickRoundRobin(Guid farmId, List<RdsServer> servers)
    {
        var counter = _roundRobinCounters.AddOrUpdate(farmId, 0, (_, v) => v + 1);
        var index = counter % servers.Count;
        // Cap counter to prevent overflow
        if (counter > 1_000_000)
            _roundRobinCounters[farmId] = index;
        return servers[index];
    }

    private static RdsServer PickRandom(List<RdsServer> servers)
    {
        return servers[Random.Shared.Next(servers.Count)];
    }
}
