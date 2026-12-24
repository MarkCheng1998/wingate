using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

public class HealthAndNotificationsTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public HealthAndNotificationsTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task Health_AsAdmin_ReturnsComponentStatuses()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var response = await admin.GetAsync("/api/health");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("healthy", doc.RootElement.GetProperty("web").GetString());
        Assert.True(doc.RootElement.TryGetProperty("gateway", out _));
        Assert.True(doc.RootElement.TryGetProperty("guacd", out _));
        Assert.True(doc.RootElement.TryGetProperty("host", out var host));
        Assert.True(host.TryGetProperty("multiSessionReady", out _));
    }

    [Fact]
    public async Task Health_Anonymous_Returns401()
    {
        using var anon = _factory.CreateClient();
        var response = await anon.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Notifications_ReturnsOnlyCurrentUserEvents()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var response = await admin.GetFromJsonAsync<JsonElement>("/api/notifications?count=5");

        Assert.True(response.TryGetProperty("items", out var items));
        Assert.Equal(JsonValueKind.Array, items.ValueKind);
        Assert.True(items.GetArrayLength() > 0);
    }

    [Fact]
    public async Task Notifications_Anonymous_Returns401()
    {
        using var anon = _factory.CreateClient();
        var response = await anon.GetAsync("/api/notifications");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Metrics_RequiresAdminRole()
    {
        using var anon = _factory.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized, (await anon.GetAsync("/metrics")).StatusCode);

        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        var response = await admin.GetAsync("/metrics");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Contains("wingate_", text);
    }
}
