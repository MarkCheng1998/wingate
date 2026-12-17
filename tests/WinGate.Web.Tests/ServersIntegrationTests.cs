using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

public class ServersIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public ServersIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
        _client = factory.CreateClient();

        // Authenticate as admin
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
    public async Task CreateServer_AsAdmin_ReturnsCreated()
    {
        var response = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-TEST-01",
            ipAddress = "192.168.1.50",
            port = 3389,
            maxSessions = 30
        });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var server = await response.Content.ReadFromJsonAsync<ServerResponse>();
        Assert.NotNull(server);
        Assert.Equal("RDS-TEST-01", server.Hostname);
        Assert.Equal("Online", server.Status);
    }

    [Fact]
    public async Task GetAllServers_ReturnsList()
    {
        // First create a server
        await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-LIST-01",
            ipAddress = "10.0.0.1",
        });

        var response = await _client.GetAsync("/api/servers");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var servers = await response.Content.ReadFromJsonAsync<List<ServerResponse>>();
        Assert.NotNull(servers);
        Assert.NotEmpty(servers);
    }

    [Fact]
    public async Task GetServerById_ReturnsCorrectOne()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-BYID",
            ipAddress = "10.0.0.99",
        });
        var created = await createResponse.Content.ReadFromJsonAsync<ServerResponse>();

        var response = await _client.GetAsync($"/api/servers/{created!.Id}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var server = await response.Content.ReadFromJsonAsync<ServerResponse>();
        Assert.Equal("RDS-BYID", server!.Hostname);
    }

    [Fact]
    public async Task UpdateServer_ChangesData()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-OLD",
            ipAddress = "10.0.0.50",
        });
        var created = await createResponse.Content.ReadFromJsonAsync<ServerResponse>();

        var updateResponse = await _client.PutAsJsonAsync($"/api/servers/{created!.Id}", new
        {
            hostname = "RDS-NEW",
            maxSessions = 100
        });

        Assert.Equal(HttpStatusCode.OK, updateResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/servers/{created.Id}");
        var updated = await getResponse.Content.ReadFromJsonAsync<ServerResponse>();
        Assert.Equal("RDS-NEW", updated!.Hostname);
        Assert.Equal(100, updated.MaxSessions);
    }

    [Fact]
    public async Task DeleteServer_RemovesIt()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-DELETE",
            ipAddress = "10.0.0.1",
        });
        var created = await createResponse.Content.ReadFromJsonAsync<ServerResponse>();

        var deleteResponse = await _client.DeleteAsync($"/api/servers/{created!.Id}");
        Assert.Equal(HttpStatusCode.OK, deleteResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/servers/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, getResponse.StatusCode);
    }

    [Fact]
    public async Task Heartbeat_UpdatesTimestamp()
    {
        var createResponse = await _client.PostAsJsonAsync("/api/servers", new
        {
            hostname = "RDS-HB",
            ipAddress = "10.0.0.2",
        });
        var created = await createResponse.Content.ReadFromJsonAsync<ServerResponse>();

        var hbResponse = await _client.PostAsync($"/api/servers/{created!.Id}/heartbeat", null);
        Assert.Equal(HttpStatusCode.OK, hbResponse.StatusCode);

        var getResponse = await _client.GetAsync($"/api/servers/{created.Id}");
        var updated = await getResponse.Content.ReadFromJsonAsync<ServerResponse>();
        Assert.NotNull(updated!.LastHeartbeat);
    }

    [Fact]
    public async Task Unauthenticated_Access_Returns401()
    {
        // Create a fresh client from the factory (no auth headers)
        using var anonClient = _factory.CreateClient();
        var response = await anonClient.GetAsync("/api/servers");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}
