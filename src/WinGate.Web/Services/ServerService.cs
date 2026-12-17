using Microsoft.EntityFrameworkCore;
using WinGate.Server;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class ServerService
{
    private readonly AppDbContext _db;
    private readonly RdsManager _rds;

    public ServerService(AppDbContext db, RdsManager rds)
    {
        _db = db;
        _rds = rds;
    }

    public async Task<List<ServerResponse>> GetAllAsync()
    {
        return await _db.Servers
            .Include(s => s.Farm)
            .OrderBy(s => s.Hostname)
            .Select(s => ToResponse(s))
            .ToListAsync();
    }

    public async Task<ServerResponse?> GetByIdAsync(Guid id)
    {
        var server = await _db.Servers.FindAsync(id);
        return server is null ? null : ToResponse(server);
    }

    public async Task<ServerResponse> CreateAsync(CreateServerRequest req)
    {
        var server = new RdsServer
        {
            Id = Guid.NewGuid(),
            Hostname = req.Hostname,
            IpAddress = req.IpAddress,
            Port = req.Port,
            MaxSessions = req.MaxSessions,
            Status = "Online",
            FarmId = req.FarmId,
            Weight = req.Weight
        };

        _db.Servers.Add(server);
        await _db.SaveChangesAsync();
        return ToResponse(server);
    }

    public async Task<bool> UpdateAsync(Guid id, UpdateServerRequest req)
    {
        var server = await _db.Servers.FindAsync(id);
        if (server is null) return false;

        if (req.Hostname is not null) server.Hostname = req.Hostname;
        if (req.IpAddress is not null) server.IpAddress = req.IpAddress;
        if (req.Port.HasValue) server.Port = req.Port.Value;
        if (req.MaxSessions.HasValue) server.MaxSessions = req.MaxSessions.Value;
        if (req.Status is not null) server.Status = req.Status;
        if (req.FarmId.HasValue) server.FarmId = req.FarmId.Value;
        if (req.Weight.HasValue) server.Weight = req.Weight.Value;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var server = await _db.Servers.FindAsync(id);
        if (server is null) return false;

        _db.Servers.Remove(server);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> HeartbeatAsync(Guid id)
    {
        var server = await _db.Servers.FindAsync(id);
        if (server is null) return false;

        server.LastHeartbeat = DateTime.UtcNow;

        // Try WMI for real session count (Windows only; silent fail on Linux)
        // 平台守卫同时满足 RdsManager 的 [SupportedOSPlatform("windows")] 约束
        if (OperatingSystem.IsWindows())
        {
            try
            {
                var metrics = _rds.GetServerMetrics();
                server.CurrentSessions = metrics.ActiveSessions;
            }
            catch
            {
                // WMI unavailable — keep existing session count, just update heartbeat
            }
        }
        server.Status = "Online";

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<ServerMetricsResponse?> GetMetricsAsync(Guid id)
    {
        var server = await _db.Servers.FindAsync(id);
        if (server is null) return null;

        if (OperatingSystem.IsWindows())
        {
            try
            {
                var metrics = _rds.GetServerMetrics();
                return new ServerMetricsResponse(
                    metrics.TotalSessions,
                    metrics.ActiveSessions,
                    metrics.DisconnectedSessions,
                    DateTime.UtcNow
                );
            }
            catch
            {
                // WMI query failed — fall through to stub
            }
        }
        // 非 Windows 平台或 WMI 不可用 — 返回空指标
        return new ServerMetricsResponse(0, 0, 0, DateTime.UtcNow);
    }

    private static ServerResponse ToResponse(RdsServer s) => new(
        s.Id,
        s.Hostname,
        s.IpAddress,
        s.Port,
        s.MaxSessions,
        s.CurrentSessions,
        s.Status,
        s.LastHeartbeat,
        s.CreatedAt,
        s.FarmId,
        s.Farm?.Name,
        s.Weight
    );
}
