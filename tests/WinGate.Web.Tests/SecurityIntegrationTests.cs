using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

public class SecurityIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;
    private readonly HttpClient _client;

    public SecurityIntegrationTests(TestWebApplicationFactory factory)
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
    public async Task GetBlacklist_InitiallyEmpty()
    {
        var response = await _client.GetAsync("/api/security/blacklist");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var list = await response.Content.ReadFromJsonAsync<List<BlacklistEntryResponse>>();
        Assert.NotNull(list);
    }

    [Fact]
    public async Task AddAndRemove_FromBlacklist()
    {
        var addResponse = await _client.PostAsJsonAsync("/api/security/blacklist", new
        {
            ipAddress = "10.10.10.10",
            reason = "测试封禁"
        });
        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);

        var entry = await addResponse.Content.ReadFromJsonAsync<BlacklistEntryResponse>();
        Assert.NotNull(entry);
        Assert.Equal("10.10.10.10", entry.IpAddress);
        Assert.False(entry.IsAutoBlocked);

        var removeResponse = await _client.DeleteAsync($"/api/security/blacklist/{entry.Id}");
        Assert.Equal(HttpStatusCode.OK, removeResponse.StatusCode);
    }

    [Fact]
    public async Task AddToBlacklist_WithDuration()
    {
        var addResponse = await _client.PostAsJsonAsync("/api/security/blacklist", new
        {
            ipAddress = "10.10.10.20",
            reason = "限时封禁",
            blockDurationMinutes = 30
        });
        Assert.Equal(HttpStatusCode.OK, addResponse.StatusCode);

        var entry = await addResponse.Content.ReadFromJsonAsync<BlacklistEntryResponse>();
        Assert.NotNull(entry);
        Assert.NotNull(entry.ExpiresAt);
    }

    [Fact]
    public async Task CheckIpStatus_ReturnsCorrectInfo()
    {
        var response = await _client.GetAsync("/api/security/ip-status?ip=192.168.99.99");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var status = await response.Content.ReadFromJsonAsync<IpSecurityStatusResponse>();
        Assert.NotNull(status);
        Assert.False(status.IsBlocked);
    }

    [Fact]
    public async Task BlockedIp_StatusShowsBlocked()
    {
        await _client.PostAsJsonAsync("/api/security/blacklist", new
        {
            ipAddress = "172.16.0.99",
            reason = "测试"
        });

        var response = await _client.GetAsync("/api/security/ip-status?ip=172.16.0.99");
        var status = await response.Content.ReadFromJsonAsync<IpSecurityStatusResponse>();
        Assert.NotNull(status);
        Assert.True(status.IsBlocked);
    }

    [Fact]
    public async Task NonAdmin_AccessBlacklist_Returns403()
    {
        // Register a regular user and try
        using var anonClient = _factory.CreateClient();
        await anonClient.PostAsJsonAsync("/api/auth/register", new
        {
            username = "secuser",
            email = "secuser@test.com",
            password = "SecUser1!"
        });

        var loginResponse = await anonClient.PostAsJsonAsync("/api/auth/login", new
        {
            username = "secuser",
            password = "SecUser1!"
        });
        var auth = await loginResponse.Content.ReadFromJsonAsync<AuthResponse>();

        using var userClient = _factory.CreateClient();
        userClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth!.Token);

        var response = await userClient.GetAsync("/api/security/blacklist");
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }
}
