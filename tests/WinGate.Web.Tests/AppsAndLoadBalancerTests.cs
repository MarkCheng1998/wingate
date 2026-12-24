using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Tests;

public class AppsAndLoadBalancerTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public AppsAndLoadBalancerTests(TestWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task AppResponse_ReportsRealActiveSessionCount()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        var server = await TestHelpers.CreateServerAsync(admin);
        var app = await TestHelpers.CreateAppAsync(admin, server.Id);
        Assert.Equal(0, app.ActiveSessionCount);

        await TestHelpers.SeedSessionAsync(_factory, appId: app.Id, serverId: server.Id, state: "Active");
        await TestHelpers.SeedSessionAsync(_factory, appId: app.Id, serverId: server.Id, state: "Active");
        await TestHelpers.SeedSessionAsync(_factory, appId: app.Id, serverId: server.Id, state: "LoggedOff");
        await TestHelpers.SeedSessionAsync(_factory, appId: app.Id, serverId: server.Id, state: "Disconnected");

        var byId = await admin.GetFromJsonAsync<AppResponse>($"/api/apps/{app.Id}");
        Assert.Equal(2, byId!.ActiveSessionCount);

        var list = await admin.GetFromJsonAsync<List<AppResponse>>("/api/apps");
        Assert.Equal(2, list!.Single(a => a.Id == app.Id).ActiveSessionCount);
    }

    [Fact]
    public async Task LoadBalancer_LeastSessions_UsesSessionsTable()
    {
        var farm = new ServerFarm
        {
            Name = $"farm-{Guid.NewGuid():N}",
            LoadBalancingMode = "LeastSessions",
            IsEnabled = true
        };
        var busy = new RdsServer
        {
            Hostname = $"busy-{Guid.NewGuid():N}"[..20],
            IpAddress = "10.1.1.1",
            Status = "Online",
            MaxSessions = 100,
            Farm = farm
        };
        var idle = new RdsServer
        {
            Hostname = $"idle-{Guid.NewGuid():N}"[..20],
            IpAddress = "10.1.1.2",
            Status = "Online",
            MaxSessions = 100,
            Farm = farm
        };

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            db.ServerFarms.Add(farm);
            db.Servers.AddRange(busy, idle);
            db.Sessions.AddRange(
                new RdsSession
                {
                    UserId = Guid.Parse(TestHelpers.AdminId),
                    ServerId = busy.Id,
                    State = "Active",
                    LastSeenAt = DateTime.UtcNow
                },
                new RdsSession
                {
                    UserId = Guid.Parse(TestHelpers.AdminId),
                    ServerId = busy.Id,
                    State = "Active",
                    LastSeenAt = DateTime.UtcNow
                });
            await db.SaveChangesAsync();
        });

        var lb = _factory.Services.GetRequiredService<LoadBalancerService>();
        var picked = await lb.GetBestServerAsync(farm.Id);

        Assert.NotNull(picked);
        Assert.Equal(idle.Id, picked!.Id);
    }

    [Fact]
    public async Task RemoteAppLaunch_AndConnectApp_BindGatewayConnectionToSession()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        var server = await TestHelpers.CreateServerAsync(admin);
        var app = await TestHelpers.CreateAppAsync(admin, server.Id);

        var mismatch = await admin.PostAsJsonAsync($"/api/apps/{app.Id}/launch", new
        {
            appId = Guid.NewGuid(),
            username = "rds-user",
            password = "rds-pass"
        });
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        var launchResponse = await admin.PostAsJsonAsync($"/api/apps/{app.Id}/launch", new
        {
            appId = app.Id,
            username = "rds-user",
            password = "rds-pass"
        });

        Assert.Equal(HttpStatusCode.OK, launchResponse.StatusCode);
        var launch = await launchResponse.Content.ReadFromJsonAsync<RemoteAppConnectionResponse>();
        Assert.NotNull(launch);
        Assert.False(string.IsNullOrWhiteSpace(launch!.LaunchId));
        Assert.True(launch.SessionId.HasValue);

        var created = await TestHelpers.GetSessionAsync(_factory, launch.SessionId!.Value);
        Assert.Equal("Active", created.State);
        Assert.Equal(app.Id, created.PublishedAppId);
        Assert.Equal(server.Id, created.ServerId);

        var connectResponse = await admin.PostAsJsonAsync("/api/guac/connect-app", new
        {
            launchId = launch.LaunchId
        });

        Assert.Equal(HttpStatusCode.OK, connectResponse.StatusCode);
        var bound = await TestHelpers.GetSessionAsync(_factory, launch.SessionId.Value);
        Assert.False(string.IsNullOrWhiteSpace(bound.ConnectionId));

        // launchId 是一次性凭据，重复兑换必须失败。
        var replay = await admin.PostAsJsonAsync("/api/guac/connect-app", new
        {
            launchId = launch.LaunchId
        });
        Assert.Equal(HttpStatusCode.BadRequest, replay.StatusCode);

        // 回归：含 PublishedApp 导航会话的列表序列化不能因循环引用返回 500。
        var sessionsResponse = await admin.GetAsync("/api/sessions");
        Assert.Equal(HttpStatusCode.OK, sessionsResponse.StatusCode);
    }

    [Fact]
    public async Task ConnectApp_LegacyRawFields_RequiresRegisteredOnlineServer()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var spoofed = await admin.PostAsJsonAsync("/api/guac/connect-app", new
        {
            hostname = "evil.example.com",
            port = 3389,
            username = "u",
            password = "p",
            remoteAppProgram = "notepad.exe"
        });
        Assert.Equal(HttpStatusCode.BadRequest, spoofed.StatusCode);

        var server = await TestHelpers.CreateServerAsync(admin);
        var ok = await admin.PostAsJsonAsync("/api/guac/connect-app", new
        {
            hostname = server.Hostname,
            port = 9999,
            username = "u",
            password = "p",
            remoteAppProgram = "notepad.exe"
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        using var doc = JsonDocument.Parse(await ok.Content.ReadAsStringAsync());
        var parameters = doc.RootElement.GetProperty("parameters");
        Assert.Equal(server.Hostname, parameters.GetProperty("hostname").GetString());
        Assert.Equal(server.Port, parameters.GetProperty("port").GetInt32());

        var offline = await admin.PutAsJsonAsync($"/api/servers/{server.Id}", new
        {
            status = "Offline"
        });
        Assert.Equal(HttpStatusCode.OK, offline.StatusCode);

        var rejected = await admin.PostAsJsonAsync("/api/guac/connect-app", new
        {
            hostname = server.Hostname,
            remoteAppProgram = "notepad.exe"
        });
        Assert.Equal(HttpStatusCode.Forbidden, rejected.StatusCode);
    }
}
