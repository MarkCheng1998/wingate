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
        return await _db.PublishedApps
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => ToResponse(a))
            .ToListAsync();
    }

    public async Task<AppResponse?> GetByIdAsync(Guid id)
    {
        var app = await _db.PublishedApps.FindAsync(id);
        return app is null ? null : ToResponse(app);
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
        return ToResponse(app);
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

    private static AppResponse ToResponse(PublishedApp a) => new(
        a.Id,
        a.Name,
        a.DisplayName,
        a.ExecutablePath,
        a.CommandLine,
        a.IconPath,
        a.IsEnabled,
        a.CreatedAt,
        0, // ActiveSessionCount — placeholder until session tracking wired in
        a.ServerId,
        a.Server?.Hostname,
        a.RemoteAppProgram,
        a.WorkingDirectory
    );
}
