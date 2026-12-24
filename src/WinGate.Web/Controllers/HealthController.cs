using System.Net.Sockets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Server;

namespace WinGate.Web.Controllers;

/// <summary>
/// 供管理员查看跨进程依赖的健康状态。Gateway 与 guacd 是独立进程，
/// 前端无法直接探测（跨域/无 CORS），因此由 Web 侧聚合。
/// </summary>
[ApiController]
[Route("api/[controller]")]
[Authorize(Roles = "Admin")]
public class HealthController : ControllerBase
{
    private readonly IConfiguration _config;
    private readonly IHttpClientFactory _httpFactory;
    private readonly RdsManager _rds;

    public HealthController(IConfiguration config, IHttpClientFactory httpFactory, RdsManager rds)
    {
        _config = config;
        _httpFactory = httpFactory;
        _rds = rds;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var gateway = await CheckGatewayAsync();
        var guacd = await CheckGuacdAsync();
        return Ok(new
        {
            web = "healthy",
            gateway,
            guacd,
            host = _rds.GetHostMultiSessionInfo(),
            timestamp = DateTime.UtcNow
        });
    }

    private async Task<string> CheckGatewayAsync()
    {
        var host = _config["Gateway:Host"] ?? "localhost";
        var port = _config["Gateway:Port"] ?? "5001";
        var scheme = (_config["Gateway:Scheme"] ?? "http").ToLowerInvariant();
        if (scheme != "http" && scheme != "https") scheme = "http";

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var client = _httpFactory.CreateClient();
            var response = await client.GetAsync($"{scheme}://{host}:{port}/health", cts.Token);
            return response.IsSuccessStatusCode
                ? "healthy"
                : $"unhealthy ({(int)response.StatusCode})";
        }
        catch (Exception ex)
        {
            return $"unreachable: {ex.GetType().Name}";
        }
    }

    private async Task<string> CheckGuacdAsync()
    {
        var host = _config["Guacd:Host"] ?? "localhost";
        var port = int.TryParse(_config["Guacd:Port"], out var p) ? p : 4822;

        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            using var tcp = new TcpClient();
            await tcp.ConnectAsync(host, port, cts.Token);
            return "healthy";
        }
        catch
        {
            return "unreachable";
        }
    }
}
