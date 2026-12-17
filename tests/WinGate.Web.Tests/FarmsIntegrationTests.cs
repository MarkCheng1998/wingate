using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

public class FarmsIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public FarmsIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();

        var loginResponse = _client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "admin",
            password = "Admin123!"
        }).Result;

        var auth = loginResponse.Content.ReadFromJsonAsync<AuthResponse>().Result;
        _client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.Token);
    }

    [Fact]
    public async Task CreateFarm_ReturnsCreated()
    {
        var response = await _client.PostAsJsonAsync("/api/farms", new
        {
            name = "测试农场",
            description = "测试用",
            loadBalancingMode = "LeastSessions"
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var farm = await response.Content.ReadFromJsonAsync<FarmResponse>();
        Assert.NotNull(farm);
        Assert.Equal("测试农场", farm.Name);
        Assert.Equal("LeastSessions", farm.LoadBalancingMode);
    }

    [Fact]
    public async Task GetAllFarms_ReturnsList()
    {
        await _client.PostAsJsonAsync("/api/farms", new { name = "农场列表测试" });

        var response = await _client.GetAsync("/api/farms");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var farms = await response.Content.ReadFromJsonAsync<List<FarmResponse>>();
        Assert.NotNull(farms);
        Assert.NotEmpty(farms);
    }

    [Fact]
    public async Task UpdateFarm_ChangesData()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/farms", new { name = "旧名称" });
        var created = await createResponse.Content.ReadFromJsonAsync<FarmResponse>();

        var updateResponse = await _client.PutAsJsonAsync($"/api/farms/{created!.Id}", new
        {
            name = "新名称",
            description = "更新描述"
        });
        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/farms/{created.Id}");
        var farm = await getResponse.Content.ReadFromJsonAsync<FarmResponse>();
        Assert.Equal("新名称", farm!.Name);
        Assert.Equal("更新描述", farm.Description);
    }

    [Fact]
    public async Task DeleteFarm_RemovesIt()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/farms", new { name = "待删除农场" });
        var created = await createResponse.Content.ReadFromJsonAsync<FarmResponse>();

        var deleteResponse = await _client.DeleteAsync($"/api/farms/{created!.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/farms/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task AssignServer_ToFarm()
    {
        var createFarmResponse = await _client.PostAsJsonAsync("/api/farms", new { name = "负载均衡农场" });
        var farm = await createFarmResponse.Content.ReadFromJsonAsync<FarmResponse>();

        var createServerResponse = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "FARM-SRV-01",
            ipAddress = "192.168.99.1"
        });
        var server = await createServerResponse.Content.ReadFromJsonAsync<ServerResponse>();

        var assignResponse = await _client.PostAsJsonAsync(
            $"/api/servers/{server!.Id}/assign-farm",
            new { farmId = farm!.Id });
        Assert.Equal(HttpStatusCode.OK, assignResponse.StatusCode);
    }

    [Fact]
    public async Task NonAdmin_AccessFarms_Returns403()
    {
        using var anonClient = _factory.CreateClient();
        await anonClient.PostAsJsonAsync("/api/auth/register", new
        {
            username = "farmuser",
            email = "farmuser@test.com",
            password = "FarmUser1!"
        });

        var loginResponse = await anonClient.PostAsJsonAsync("/api/auth/login", new
        {
            username = "farmuser",
            password = "FarmUser1!"
        });
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();

        using var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.Token);

        var response = await userClient.GetAsync("/api/farms");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
