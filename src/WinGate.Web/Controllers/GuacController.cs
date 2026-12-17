using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class GuacController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IConnectionTicketService _tickets;
    private readonly IRemoteAppLaunchCache _launchCache;

    public GuacController(
        IConfiguration config,
        IConnectionTicketService tickets,
        IRemoteAppLaunchCache launchCache)
    {
        _config = config;
        _tickets = tickets;
        _launchCache = launchCache;
    }

    private string GatewayWsUrl
    {
        get
        {
            var host = _config["Gateway:Host"] ?? "localhost";
            var port = _config["Gateway:Port"] ?? "5001";
            // Prefer wss when the site is served over HTTPS and Gateway:Host is
            // a public host; dev/proxy setups can override Gateway:Scheme.
            var scheme = (_config["Gateway:Scheme"] ?? "ws").ToLowerInvariant();
            var wsProtocol = scheme == "wss" ? "wss" : "ws";
            return $"{wsProtocol}://{host}:{port}/gateway/ws";
        }
    }

    /// <summary>
    /// Create a Guacamole tunnel connection for a full remote desktop.
    /// Returns the WebSocket URL plus a short-lived ticket for the handshake.
    /// </summary>
    [HttpPost("connect")]
    public IActionResult CreateConnection([FromBody] GuacConnectionRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Hostname))
            return BadRequest(new { error = "hostname is required" });

        var connectionId = Guid.NewGuid().ToString("N");
        var ticket = _tickets.Issue(CurrentUserId, CurrentMaxSessions);

        return Ok(new
        {
            connectionId,
            wsUrl = GatewayWsUrl,
            ticket,
            protocol = "rdp",
            parameters = new
            {
                hostname = request.Hostname,
                port = request.Port,
                username = request.Username ?? "",
                password = request.Password ?? "",
                width = request.Width ?? 1280,
                height = request.Height ?? 720,
                dpi = 96,
                colorDepth = 16,
                disableAudio = false,
                enablePrinting = request.EnablePrinting ?? false,
                enableDrive = false,
                printerName = request.PrinterName ?? "WinGate Printer"
            }
        });
    }

    /// <summary>
    /// Create a Guacamole tunnel connection for a published remote application.
    /// Credentials and the program to launch come from the server-issued
    /// RemoteAppConnectionResponse (via the launch flow), never from browser state.
    /// </summary>
    [HttpPost("connect-app")]
    public IActionResult CreateAppConnection([FromBody] GuacAppConnectionRequest request)
    {
        string hostname;
        int port;
        string username;
        string password;
        string program;
        string dir;
        string args;

        if (!string.IsNullOrWhiteSpace(request.LaunchId))
        {
            // Preferred path: exchange the opaque launch id for credentials that
            // never left the server. Single-use + user-scoped inside the cache.
            var creds = _launchCache.Take(request.LaunchId, CurrentUserId);
            if (creds == null)
                return BadRequest(new { error = "启动凭据无效或已过期，请重新从应用管理页启动" });

            hostname = creds.Hostname;
            port = creds.Port;
            username = creds.Username;
            password = creds.Password;
            program = creds.RemoteAppProgram;
            dir = creds.RemoteAppDir;
            args = creds.RemoteAppArgs;
        }
        else
        {
            // Legacy path kept for older clients that still POST raw fields.
            if (string.IsNullOrWhiteSpace(request.Hostname))
                return BadRequest(new { error = "hostname is required" });
            hostname = request.Hostname;
            port = request.Port;
            username = request.Username ?? "";
            password = request.Password ?? "";
            program = request.RemoteAppProgram ?? "";
            dir = request.RemoteAppDir ?? "";
            args = request.RemoteAppArgs ?? "";
        }

        if (string.IsNullOrWhiteSpace(program))
            return BadRequest(new { error = "remoteAppProgram is required" });

        var connectionId = Guid.NewGuid().ToString("N");
        var ticket = _tickets.Issue(CurrentUserId, CurrentMaxSessions);

        return Ok(new
        {
            connectionId,
            wsUrl = GatewayWsUrl,
            ticket,
            protocol = "rdp",
            parameters = new
            {
                hostname,
                port,
                username,
                password,
                width = request.Width ?? 1280,
                height = request.Height ?? 720,
                dpi = 96,
                colorDepth = 16,
                disableAudio = true,
                enablePrinting = request.EnablePrinting ?? false,
                enableDrive = false,
                remoteApp = program,
                remoteAppDir = dir,
                remoteAppArgs = args
            }
        });
    }

    private string CurrentUserId =>
        User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "unknown";

    private int CurrentMaxSessions =>
        int.TryParse(User.FindFirstValue("maxSessions"), out var m) ? m : 1;
}

public record GuacConnectionRequest(
    string Hostname,
    int Port = 3389,
    string? Username = null,
    string? Password = null,
    int? Width = null,
    int? Height = null,
    bool? EnablePrinting = null,
    string? PrinterName = null
);

public record GuacAppConnectionRequest(
    string? LaunchId = null,
    string Hostname = "",
    int Port = 3389,
    string Username = "",
    string Password = "",
    string RemoteAppProgram = "",
    string? RemoteAppDir = null,
    string? RemoteAppArgs = null,
    int? Width = null,
    int? Height = null,
    bool? EnablePrinting = null
);
