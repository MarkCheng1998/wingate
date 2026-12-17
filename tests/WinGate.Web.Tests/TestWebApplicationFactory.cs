using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using WinGate.Web.Data;

namespace WinGate.Web.Tests;

/// <summary>
/// Test fixture that replaces the real database with an in-memory store
/// and seeds a test admin user.
/// </summary>
public class TestWebApplicationFactory : WebApplicationFactory<Program>
{
    private static readonly object _lock = new();
    private static bool _seeded;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.ConfigureServices(services =>
        {
            // Remove real DbContext registration
            services.RemoveAll<DbContextOptions<AppDbContext>>();
            services.RemoveAll<AppDbContext>();

            // Add in-memory database (shared across tests via factory)
            services.AddDbContext<AppDbContext>(options =>
                options.UseInMemoryDatabase("WinGateTests"));

            // Ensure DB is created and seeded (once only)
            var sp = services.BuildServiceProvider();
            using var scope = sp.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.Database.EnsureCreated();

            lock (_lock)
            {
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
