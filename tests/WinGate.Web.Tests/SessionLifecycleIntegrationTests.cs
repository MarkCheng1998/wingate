using System.Net;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WinGate.Shared.Models;
using WinGate.Web.Services;

namespace WinGate.Web.Tests;

public class SessionLifecycleIntegrationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public SessionLifecycleIntegrationTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    private HttpClient CreateInternalClient()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Internal-ApiKey", TestHelpers.InternalApiKey);
        return client;
    }

    [Fact]
    public async Task InternalHeartbeat_WithoutApiKey_Returns401()
    {
        var sessionId = (await TestHelpers.SeedSessionAsync(_factory)).Id;
        using var anon = _factory.CreateClient();

        var response = await anon.PostAsJsonAsync("/api/internal/sessions/heartbeat", new { sessionId });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task InternalHeartbeat_UpdatesLeaseAndTraffic()
    {
        var old = DateTime.UtcNow.AddMinutes(-5);
        var sessionId = (await TestHelpers.SeedSessionAsync(_factory, lastSeenAt: old)).Id;
        using var internalClient = CreateInternalClient();

        var response = await internalClient.PostAsJsonAsync("/api/internal/sessions/heartbeat", new
        {
            sessionId,
            bytesSent = 1234L,
            bytesReceived = 567L
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var refreshed = await TestHelpers.GetSessionAsync(_factory, sessionId);
        Assert.True(refreshed.LastSeenAt > old);
        Assert.Equal(1234, refreshed.BytesSent);
        Assert.Equal(567, refreshed.BytesReceived);
    }

    [Fact]
    public async Task TunnelClose_MarksSessionDisconnected_AndPersistsTraffic()
    {
        var sessionId = (await TestHelpers.SeedSessionAsync(_factory)).Id;
        using var internalClient = CreateInternalClient();

        var response = await internalClient.PostAsJsonAsync("/api/internal/sessions/end", new
        {
            sessionId,
            reason = "test-close",
            bytesSent = 100L,
            bytesReceived = 50L
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var closed = await TestHelpers.GetSessionAsync(_factory, sessionId);
        Assert.Equal("Disconnected", closed.State);
        Assert.NotNull(closed.DisconnectedAt);
        Assert.Equal(100, closed.BytesSent);
        Assert.Equal(50, closed.BytesReceived);

        // 重复回调应幂等，覆盖浏览器先 DELETE、网关随后再回调的竞态。
        var again = await internalClient.PostAsJsonAsync("/api/internal/sessions/end", new { sessionId });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Equal("Disconnected", (await TestHelpers.GetSessionAsync(_factory, sessionId)).State);
    }

    [Fact]
    public async Task TunnelClose_DoesNotRevertLoggedOffSession()
    {
        var sessionId = (await TestHelpers.SeedSessionAsync(_factory, state: "LoggedOff")).Id;
        using var internalClient = CreateInternalClient();

        var response = await internalClient.PostAsJsonAsync("/api/internal/sessions/end", new
        {
            sessionId,
            bytesSent = 10L,
            bytesReceived = 20L
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var session = await TestHelpers.GetSessionAsync(_factory, sessionId);
        Assert.Equal("LoggedOff", session.State);
        Assert.Equal(10, session.BytesSent);
        Assert.Equal(20, session.BytesReceived);
    }

    [Fact]
    public async Task EndSession_OwnSession_LogsOffAndMovesToHistory()
    {
        var sessionId = (await TestHelpers.SeedSessionAsync(_factory)).Id;
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var response = await admin.DeleteAsync($"/api/sessions/{sessionId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("LoggedOff", (await TestHelpers.GetSessionAsync(_factory, sessionId)).State);

        var active = await admin.GetFromJsonAsync<List<RdsSession>>("/api/sessions");
        Assert.DoesNotContain(active!, s => s.Id == sessionId);

        var history = await admin.GetFromJsonAsync<List<RdsSession>>("/api/sessions/history");
        Assert.Contains(history!, s => s.Id == sessionId);
    }

    [Fact]
    public async Task SessionLists_FilterActiveAndDisconnectedFromHistory()
    {
        var activeId = (await TestHelpers.SeedSessionAsync(_factory, state: "Active")).Id;
        var disconnectedId = (await TestHelpers.SeedSessionAsync(_factory, state: "Disconnected")).Id;
        var loggedOffId = (await TestHelpers.SeedSessionAsync(_factory, state: "LoggedOff")).Id;
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var active = await admin.GetFromJsonAsync<List<RdsSession>>("/api/sessions");
        Assert.Contains(active!, s => s.Id == activeId);
        Assert.Contains(active!, s => s.Id == disconnectedId);
        Assert.DoesNotContain(active!, s => s.Id == loggedOffId);

        var history = await admin.GetFromJsonAsync<List<RdsSession>>("/api/sessions/history");
        Assert.Contains(history!, s => s.Id == loggedOffId);
        Assert.DoesNotContain(history!, s => s.Id == activeId);
    }

    [Fact]
    public async Task LeaseMonitor_ReclaimsStaleButNotFreshSessions()
    {
        var staleId = (await TestHelpers.SeedSessionAsync(
            _factory,
            state: "Active",
            lastSeenAt: DateTime.UtcNow.AddMinutes(-10))).Id;
        var freshId = (await TestHelpers.SeedSessionAsync(
            _factory,
            state: "Active",
            lastSeenAt: DateTime.UtcNow)).Id;

        var monitor = new SessionLeaseMonitor(
            _factory.Services.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<SessionLeaseMonitor>.Instance);

        var reclaimed = await monitor.ReclaimStaleSessionsAsync();

        Assert.True(reclaimed >= 1);
        Assert.Equal("LoggedOff", (await TestHelpers.GetSessionAsync(_factory, staleId)).State);
        Assert.Equal("Active", (await TestHelpers.GetSessionAsync(_factory, freshId)).State);
    }

    [Fact]
    public async Task GuacConnect_RejectsUnknownServer_AndRecordsDesktopSessionForValidServer()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        var unknown = await admin.PostAsJsonAsync("/api/guac/connect", new
        {
            serverId = Guid.NewGuid(),
            username = "u",
            password = "p"
        });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        var server = await TestHelpers.CreateServerAsync(admin);
        var response = await admin.PostAsJsonAsync("/api/guac/connect", new
        {
            serverId = server.Id,
            username = "u",
            password = "p"
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var sessionId = Guid.Parse(doc.RootElement.GetProperty("sessionId").GetString()!);
        var session = await TestHelpers.GetSessionAsync(_factory, sessionId);
        Assert.Equal("Active", session.State);
        Assert.Equal(server.Id, session.ServerId);
        Assert.NotNull(session.ConnectionId);
    }

    [Fact]
    public async Task GuacConnect_UsesLatestMaxSessionsFromDatabase()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        // 管理员登录时 JWT 里的 maxSessions claim 是旧值；通过 API 修改后应立刻生效。
        var update = await admin.PutAsJsonAsync($"/api/users/{TestHelpers.AdminId}/max-sessions", new
        {
            maxSessions = 4
        });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var server = await TestHelpers.CreateServerAsync(admin);
        var response = await admin.PostAsJsonAsync("/api/guac/connect", new
        {
            serverId = server.Id,
            username = "u",
            password = "p"
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var ticket = doc.RootElement.GetProperty("ticket").GetString();
        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(ticket);
        Assert.Contains(jwt.Claims, c => c.Type == "maxSessions" && c.Value == "4");
    }
}
