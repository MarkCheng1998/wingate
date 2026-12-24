using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class FarmsController : ControllerBase
{
    private readonly FarmService _farm;
    private readonly AuditService _audit;

    public FarmsController(FarmService farm, AuditService audit)
    {
        _farm = farm;
        _audit = audit;
    }

    [HttpGet]
    public async Task<IActionResult> GetAll()
    {
        var farms = await _farm.GetAllAsync();
        return Ok(farms);
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id)
    {
        var farm = await _farm.GetByIdAsync(id);
        if (farm == null) return NotFound();
        return Ok(farm);
    }

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateFarmRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return BadRequest(new { error = "农场名称不能为空" });

        FarmResponse farm;
        try
        {
            farm = await _farm.CreateAsync(request);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        await _audit.LogAsync("Farm.Create", $"农场 '{request.Name}' 已创建");
        return CreatedAtAction(nameof(GetById), new { id = farm.Id }, farm);
    }

    [HttpPut("{id:guid}")]
    public async Task<IActionResult> Update(Guid id, [FromBody] UpdateFarmRequest request)
    {
        bool updated;
        try
        {
            updated = await _farm.UpdateAsync(id, request);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
        if (!updated) return NotFound();
        await _audit.LogAsync("Farm.Update", $"农场 {id} 已更新");
        return Ok(new { message = "已更新" });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id)
    {
        var deleted = await _farm.DeleteAsync(id);
        if (!deleted) return NotFound();
        await _audit.LogAsync("Farm.Delete", $"农场 {id} 已删除");
        return Ok(new { message = "已删除" });
    }

    // 兼容旧客户端的迁移提示端点：无 I/O，同步返回即可（避免 CS1998）
    [HttpPost("assign-server")]
    public IActionResult AssignServer([FromBody] AssignServerToFarmRequest request) =>
        BadRequest(new { error = "请使用 /api/servers/{serverId}/assign-farm 端点" });
}
