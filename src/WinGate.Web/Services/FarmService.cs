using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class FarmService
{
    private readonly AppDbContext _db;

    public FarmService(AppDbContext db) => _db = db;

    public async Task<List<FarmResponse>> GetAllAsync()
    {
        return await _db.ServerFarms
            .OrderBy(f => f.Name)
            .Select(f => new FarmResponse(
                f.Id,
                f.Name,
                f.Description,
                f.LoadBalancingMode,
                f.IsEnabled,
                f.Servers.Count,
                f.Servers.Sum(s => s.CurrentSessions),
                f.CreatedAt
            ))
            .ToListAsync();
    }

    public async Task<FarmResponse?> GetByIdAsync(Guid id)
    {
        return await _db.ServerFarms
            .Where(f => f.Id == id)
            .Select(f => new FarmResponse(
                f.Id,
                f.Name,
                f.Description,
                f.LoadBalancingMode,
                f.IsEnabled,
                f.Servers.Count,
                f.Servers.Sum(s => s.CurrentSessions),
                f.CreatedAt
            ))
            .FirstOrDefaultAsync();
    }

    public async Task<FarmResponse> CreateAsync(CreateFarmRequest req)
    {
        await ValidateNameAsync(req.Name, excludeId: null);
        ValidateMode(req.LoadBalancingMode);

        var farm = new ServerFarm
        {
            Id = Guid.NewGuid(),
            Name = req.Name.Trim(),
            Description = req.Description,
            LoadBalancingMode = req.LoadBalancingMode,
            IsEnabled = true
        };
        _db.ServerFarms.Add(farm);
        await _db.SaveChangesAsync();

        return new FarmResponse(farm.Id, farm.Name, farm.Description,
            farm.LoadBalancingMode, farm.IsEnabled, 0, 0, farm.CreatedAt);
    }

    public async Task<bool> UpdateAsync(Guid id, UpdateFarmRequest req)
    {
        var farm = await _db.ServerFarms.FindAsync(id);
        if (farm == null) return false;

        if (req.Name is not null)
        {
            await ValidateNameAsync(req.Name, excludeId: id);
            farm.Name = req.Name.Trim();
        }
        if (req.Description is not null) farm.Description = req.Description;
        if (req.LoadBalancingMode is not null)
        {
            ValidateMode(req.LoadBalancingMode);
            farm.LoadBalancingMode = req.LoadBalancingMode;
        }
        if (req.IsEnabled.HasValue) farm.IsEnabled = req.IsEnabled.Value;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var farm = await _db.ServerFarms
            .Include(f => f.Servers)
            .FirstOrDefaultAsync(f => f.Id == id);
        if (farm == null) return false;

        // Unassign all servers from this farm
        foreach (var server in farm.Servers)
            server.FarmId = null;

        _db.ServerFarms.Remove(farm);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> AssignServerAsync(Guid serverId, Guid farmId)
    {
        var server = await _db.Servers.FindAsync(serverId);
        var farm = await _db.ServerFarms.FindAsync(farmId);
        if (server == null || farm == null) return false;

        server.FarmId = farmId;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> UnassignServerAsync(Guid serverId)
    {
        var server = await _db.Servers.FindAsync(serverId);
        if (server == null) return false;

        server.FarmId = null;
        await _db.SaveChangesAsync();
        return true;
    }

    private async Task ValidateNameAsync(string name, Guid? excludeId)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("农场名称不能为空");

        var trimmed = name.Trim();
        var exists = await _db.ServerFarms.AnyAsync(f =>
            f.Name == trimmed && (!excludeId.HasValue || f.Id != excludeId.Value));
        if (exists) throw new ArgumentException("农场名称已存在");
    }

    private static void ValidateMode(string mode)
    {
        if (mode is not ("LeastSessions" or "RoundRobin" or "Random"))
            throw new ArgumentException("不支持的负载均衡模式");
    }
}
