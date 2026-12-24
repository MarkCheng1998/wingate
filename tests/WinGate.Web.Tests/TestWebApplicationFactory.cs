using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WinGate.Web.Data;

namespace WinGate.Web.Tests;

/// <summary>
/// Test fixture that replaces the real database with a shared in-memory
/// SQLite database and seeds a test admin user.
///
/// SQLite (not EF InMemory) is required because IpSecurityService uses
/// ExecuteDeleteAsync/ExecuteUpdateAsync, which the InMemory provider cannot
/// translate. SQLite also matches the production standalone provider.
/// </summary>
public class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly object _lock = new();
    private static bool _seeded;

    // Shared-cache in-memory SQLite: every DbContext opens its own connection
    // (SqliteConnection is not thread-safe to share), while the anchor connection
    // keeps the database alive for the whole process.
    private static readonly string _connectionString =
        $"Data Source=file:wingate-tests-{Guid.NewGuid():N}?mode=memory&cache=shared";
    private static readonly SqliteConnection _anchor = CreateAnchor();

    private static SqliteConnection CreateAnchor()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        return connection;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        // The registration API is disabled by default (P1-2). Tests that create
        // regular users explicitly opt in to the legacy open-registration path.
        builder.ConfigureAppConfiguration((_, config) =>
        {
            config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Register:Enabled"] = "true",
                ["Gateway:InternalApiKey"] = "test-internal-key"
            });
        });

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            services.AddDbContext<AppDbContext>(options =>
                options.UseSqlite(_connectionString));

            lock (_lock)
            {
                var sp = services.BuildServiceProvider();
                using var scope = sp.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

                // 走与生产启动同一条带锁迁移路径，避免并发 EnsureCreated 建表冲突。
                DbMigrationService.Apply(
                    db, Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance);

                if (!_seeded)
                {
                    _seeded = true;
                    db.Users.Add(new Shared.Models.User
                    {
                        Id = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                        Username = "admin",
                        Email = "admin@wingate.test",
                        PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin123!"),
                        Role = "Admin",
                        IsActive = true
                    });
                    db.SaveChanges();
                }
            }
        });
    }
}
