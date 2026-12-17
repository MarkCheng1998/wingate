using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ServersController : ControllerBase
{
    private readonly ServerService _servers;
    private readonly FarmService _farm;

    public ServersController(ServerService servers, FarmService farm)
    {
        _servers = servers;
        _farm = farm;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var servers = await _servers.GetAllAsync();
        return Ok(servers);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var server = await _servers.GetByIdAsync(id);
        if (server is null) return NotFound();
        return Ok(server);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Create([FromBody] CreateServerRequest req)
    {
        var server = await _servers.CreateAsync(req);
        return CreatedAtAction(nameof(GetById), new { id = server.Id }, server);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateServerRequest req)
    {
        var ok = await _servers.UpdateAsync(id, req);
        if (!ok) return NotFound();
        return Ok(new { message = "Server updated" });
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var ok = await _servers.DeleteAsync(id);
        if (!ok) return NotFound();
        return Ok(new { message = "Server removed" });
    }

    [HttpPost("{id:guid}/heartbeat")]
    public async Task<IActionResult> Heartbeat(Guid id)
    {
        var ok = await _servers.HeartbeatAsync(id);
        if (!ok) return NotFound();
        return Ok(new { message = "Heartbeat received" });
    }

    [HttpGet("{id:guid}/metrics")]
    public async Task<IActionResult> GetMetrics(Guid id)
    {
        var metrics = await _servers.GetMetricsAsync(id);
        if (metrics is null) return NotFound();
        return Ok(metrics);
    }

    [HttpPost("{id:guid}/assign-farm")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> AssignFarm(Guid id, [FromBody] AssignServerToFarmRequest request)
    {
        var ok = await _farm.AssignServerAsync(id, request.FarmId);
        if (!ok) return NotFound();
        return Ok(new { message = "已分配到农场" });
    }

    [HttpPost("{id:guid}/unassign-farm")]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> UnassignFarm(Guid id)
    {
        var ok = await _farm.UnassignServerAsync(id);
        if (!ok) return NotFound();
        return Ok(new { message = "已从农场移除" });
    }
}
