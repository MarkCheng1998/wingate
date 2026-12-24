using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AppsController : ControllerBase
{
    private readonly AppService _apps;
    private readonly AuditService _audit;
    private readonly RemoteAppService _remoteApp;

    public AppsController(AppService apps, AuditService audit, RemoteAppService remoteApp)
    {
        _apps = apps;
        _audit = audit;
        _remoteApp = remoteApp;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var apps = await _apps.GetAllAsync();
        return Ok(apps);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var app = await _apps.GetByIdAsync(id);
        if (app is null) return NotFound();
        return Ok(app);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create([FromBody] CreateAppRequest req)
    {
        var app = await _apps.CreateAsync(req);
        await _audit.LogAsync("App.Create", $"App '{req.Name}' created");
        return CreatedAtAction(nameof(GetById), new { id = app.Id }, app);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateAppRequest req)
    {
        var ok = await _apps.UpdateAsync(id, req);
        if (!ok) return NotFound();
        await _audit.LogAsync("App.Update", $"App {id} updated");
        return Ok(new { message = "App updated" });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var ok = await _apps.DeleteAsync(id);
        if (!ok) return BadRequest(new { error = "Cannot delete — app not found or has active sessions" });
        await _audit.LogAsync("App.Delete", $"App {id} deleted");
        return Ok(new { message = "App deleted" });
    }

    [HttpPatch("{id:guid}/toggle")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Toggle(Guid id)
    {
        var ok = await _apps.ToggleAsync(id);
        if (!ok) return NotFound();
        await _audit.LogAsync("App.Toggle", $"App {id} toggled");
        return Ok(new { message = "App toggled" });
    }

    [HttpPost("{id:guid}/launch")]
    public async Task<IActionResult> LaunchApp(Guid id, [FromBody] RemoteAppLaunchRequest request)
    {
        if (request.AppId != Guid.Empty && request.AppId != id)
            return BadRequest(new { error = "请求体 appId 与路径不一致" });

        var userId = Guid.Parse(User.FindFirstValue(System.Security.Claims.ClaimTypes.NameIdentifier)!);
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        var result = await _remoteApp.LaunchRemoteAppAsync(request with { AppId = id }, userId, clientIp);
        if (result == null)
            return BadRequest(new { error = "无法启动应用——应用已禁用或没有可用服务器" });

        await _audit.LogAsync("RemoteApp.Launch", $"Launched app '{result.DisplayName}' on {result.Hostname}");
        return Ok(result);
    }
}
