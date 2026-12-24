using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class RemoteAppService
{
    private readonly AppDbContext _db;
    private readonly LoadBalancerService _lb;
    private readonly IConfiguration _config;
    private readonly IRemoteAppLaunchCache _launchCache;

    public RemoteAppService(
        AppDbContext db,
        LoadBalancerService lb,
        IConfiguration config,
        IRemoteAppLaunchCache launchCache)
    {
        _db = db;
        _lb = lb;
        _config = config;
        _launchCache = launchCache;
    }

    public async Task<RemoteAppConnectionResponse?> LaunchRemoteAppAsync(
        RemoteAppLaunchRequest request, Guid userId, string clientIp)
    {
        var app = await _db.PublishedApps
            .Include(a => a.Server)
            .FirstOrDefaultAsync(a => a.Id == request.AppId && a.IsEnabled);

        if (app == null) return null;

        // Find the best server
        RdsServer? server = null;
        if (app.ServerId.HasValue && app.Server?.Status == "Online")
        {
            server = app.Server;
        }
        else if (app.ServerId.HasValue)
        {
            server = await _lb.GetBestServerForAppAsync(app.Id);
        }
        else
        {
            server = await _db.Servers
                .FirstOrDefaultAsync(s => s.Status == "Online");
        }

        if (server == null) return null;

        // Create session record first so the opaque launch credential can carry
        // its id. connect-app then binds the gateway connectionId to this row.
        var session = new RdsSession
        {
            Id = Guid.NewGuid(),
            UserId = userId,
            ServerId = server.Id,
            PublishedAppId = app.Id,
            State = "Active",
            ClientIp = clientIp,
            ClientHostname = "",
            LastSeenAt = DateTime.UtcNow
        };
        _db.Sessions.Add(session);
        await _db.SaveChangesAsync();

        // Park credentials server-side; the browser only receives an opaque id.
        // The real program/args come from the published app definition, not from
        // browser-controlled location.state.
        var launchId = _launchCache.Store(new RemoteAppCredentials(
            UserId: userId.ToString(),
            Hostname: server.Hostname,
            Port: server.Port,
            Username: request.Username,
            Password: request.Password,
            RemoteAppProgram: string.IsNullOrWhiteSpace(app.RemoteAppProgram)
                ? app.ExecutablePath
                : app.RemoteAppProgram,
            RemoteAppDir: app.WorkingDirectory ?? "",
            RemoteAppArgs: app.CommandLine ?? "",
            SessionId: session.Id
        ));

        var gatewayHost = _config["Gateway:Host"] ?? "localhost";
        var gatewayPort = _config["Gateway:Port"] ?? "5001";
        var wsScheme = (_config["Gateway:Scheme"] ?? "ws").ToLowerInvariant() == "wss" ? "wss" : "ws";
        var wsUrl = $"{wsScheme}://{gatewayHost}:{gatewayPort}/gateway/ws";

        // Response intentionally carries NO credentials — only an opaque launchId
        // that connect-app exchanges for the parked credentials server-side.
        return new RemoteAppConnectionResponse(
            LaunchId: launchId,
            ConnectionId: launchId,
            WsUrl: wsUrl,
            AppName: app.Name,
            DisplayName: app.DisplayName,
            Hostname: server.Hostname,
            Port: server.Port,
            SessionId: session.Id
        );
    }

    public async Task<List<PublishedApp>> GetLaunchableAppsAsync()
    {
        return await _db.PublishedApps
            .Where(a => a.IsEnabled)
            .Include(a => a.Server)
            .Where(a => a.Server == null || a.Server.Status == "Online")
            .ToListAsync();
    }
}
