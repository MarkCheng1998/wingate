using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

internal static class TestHelpers
{
    public const string AdminId = "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa";
    public const string InternalApiKey = "test-internal-key";
    public const string UserPassword = "StrongPass1!";

    public static async Task<AuthResponse> LoginAsAdminAsync(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = "admin",
            password = "Admin123!"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
    }

    public static async Task<HttpClient> CreateAdminClientAsync(TestWebApplicationFactory factory)
    {
        var client = factory.CreateClient();
        var auth = await LoginAsAdminAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.Token);
        return client;
    }

    public static async Task<T> WithDbAsync<T>(
        TestWebApplicationFactory factory,
        Func<AppDbContext, Task<T>> action)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await action(db);
    }

    public static async Task WithDbAsync(
        TestWebApplicationFactory factory,
        Func<AppDbContext, Task> action)
    {
        using var scope = factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await action(db);
    }

    public static Task<RdsSession> GetSessionAsync(
        TestWebApplicationFactory factory,
        Guid sessionId) =>
        WithDbAsync(factory, db =>
            db.Sessions.AsNoTracking().SingleAsync(s => s.Id == sessionId));

    public static async Task<ServerResponse> CreateServerAsync(
        HttpClient adminClient,
        string? hostname = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var response = await adminClient.PostAsJsonAsync("/api/servers", new
        {
            hostname = hostname ?? $"RDS-{suffix}",
            ipAddress = $"10.9.{Random.Shared.Next(1, 250)}.{Random.Shared.Next(1, 250)}",
            port = 3389,
            maxSessions = 50
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<ServerResponse>())!;
    }

    public static async Task<AppResponse> CreateAppAsync(
        HttpClient adminClient,
        Guid? serverId = null,
        string? name = null)
    {
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var response = await adminClient.PostAsJsonAsync("/api/apps", new
        {
            name = name ?? $"app-{suffix}",
            displayName = "Test App",
            executablePath = "notepad.exe",
            remoteAppProgram = "notepad.exe",
            serverId
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AppResponse>())!;
    }

    public static async Task<RdsSession> SeedSessionAsync(
        TestWebApplicationFactory factory,
        string state = "Active",
        Guid? appId = null,
        Guid? serverId = null,
        string? connectionId = null,
        DateTime? lastSeenAt = null,
        long bytesSent = 0,
        long bytesReceived = 0)
    {
        var session = new RdsSession
        {
            UserId = Guid.Parse(AdminId),
            PublishedAppId = appId,
            ServerId = serverId,
            State = state,
            ClientIp = "127.0.0.1",
            ClientHostname = "test-host",
            ConnectionId = connectionId,
            LastSeenAt = lastSeenAt ?? DateTime.UtcNow,
            BytesSent = bytesSent,
            BytesReceived = bytesReceived
        };
        await WithDbAsync(factory, async db =>
        {
            db.Sessions.Add(session);
            await db.SaveChangesAsync();
        });
        return session;
    }
}
