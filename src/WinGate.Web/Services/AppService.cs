using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class AppService
{
    private readonly AppDbContext _db;

    public AppService(AppDbContext db) => _db = db;

    public async Task<List<AppResponse>> GetAllAsync()
    {
        var apps = await _db.PublishedApps
            .OrderByDescending(a => a.CreatedAt)
            .ToListAsync();

        var appIds = apps.Select(a => a.Id).ToList();
        var counts = appIds.Count == 0
            ? new Dictionary<Guid, int>()
            : await _db.Sessions
                .Where(s => s.PublishedAppId.HasValue
                            && s.State == "Active"
                            && appIds.Contains(s.PublishedAppId.Value))
                .GroupBy(s => s.PublishedAppId!.Value)
                .Select(g => new { AppId = g.Key, Count = g.Count() })
                .ToDictionaryAsync(x => x.AppId, x => x.Count);

        return apps.Select(a => ToResponse(a, counts.GetValueOrDefault(a.Id))).ToList();
    }

    public async Task<AppResponse?> GetByIdAsync(Guid id)
    {
        var app = await _db.PublishedApps.FindAsync(id);
        if (app is null) return null;
        var activeCount = await _db.Sessions
            .CountAsync(s => s.PublishedAppId == id && s.State == "Active");
        return ToResponse(app, activeCount);
    }

    public async Task<AppResponse> CreateAsync(CreateAppRequest req)
    {
        var app = new PublishedApp
        {
            Id = Guid.NewGuid(),
            Name = req.Name,
            DisplayName = req.DisplayName,
            ExecutablePath = req.ExecutablePath,
            CommandLine = req.CommandLine,
            IconPath = req.IconPath,
            IsEnabled = true,
            ServerId = req.ServerId,
            RemoteAppProgram = req.RemoteAppProgram,
            WorkingDirectory = req.WorkingDirectory
        };

        _db.PublishedApps.Add(app);
        await _db.SaveChangesAsync();
        return ToResponse(app, 0);
    }

    public async Task<bool> UpdateAsync(Guid id, UpdateAppRequest req)
    {
        var app = await _db.PublishedApps.FindAsync(id);
        if (app is null) return false;

        if (req.DisplayName is not null) app.DisplayName = req.DisplayName;
        if (req.ExecutablePath is not null) app.ExecutablePath = req.ExecutablePath;
        if (req.CommandLine is not null) app.CommandLine = req.CommandLine;
        if (req.IconPath is not null) app.IconPath = req.IconPath;
        if (req.IsEnabled.HasValue) app.IsEnabled = req.IsEnabled.Value;
        if (req.ServerId.HasValue) app.ServerId = req.ServerId.Value;
        if (req.RemoteAppProgram is not null) app.RemoteAppProgram = req.RemoteAppProgram;
        if (req.WorkingDirectory is not null) app.WorkingDirectory = req.WorkingDirectory;

        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DeleteAsync(Guid id)
    {
        var app = await _db.PublishedApps
            .Include(a => a.Sessions)
            .FirstOrDefaultAsync(a => a.Id == id);

        if (app is null) return false;
        if (app.Sessions.Any(s => s.State == "Active"))
            return false; // can't delete with active sessions

        _db.PublishedApps.Remove(app);
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> ToggleAsync(Guid id)
    {
        var app = await _db.PublishedApps.FindAsync(id);
        if (app is null) return false;

        app.IsEnabled = !app.IsEnabled;
        await _db.SaveChangesAsync();
        return true;
    }

    private static AppResponse ToResponse(PublishedApp a, int activeSessionCount) => new(
        a.Id,
        a.Name,
        a.DisplayName,
        a.ExecutablePath,
        a.CommandLine,
        a.IconPath,
        a.IsEnabled,
        a.CreatedAt,
        activeSessionCount,
        a.ServerId,
        a.Server?.Hostname,
        a.RemoteAppProgram,
        a.WorkingDirectory
    );
}
