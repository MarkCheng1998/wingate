using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;

namespace WinGate.Web.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<RdsSession> Sessions => Set<RdsSession>();
    public DbSet<PublishedApp> PublishedApps => Set<PublishedApp>();
    public DbSet<RdsServer> Servers => Set<RdsServer>();
    public DbSet<ConnectionLog> ConnectionLogs => Set<ConnectionLog>();
    public DbSet<IpBlacklist> IpBlacklists => Set<IpBlacklist>();
    public DbSet<IpLoginAttempt> IpLoginAttempts => Set<IpLoginAttempt>();
    public DbSet<ServerFarm> ServerFarms => Set<ServerFarm>();
    public DbSet<EmailVerificationCode> EmailVerificationCodes => Set<EmailVerificationCode>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(u => u.Username).IsUnique();
            e.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<RdsSession>(e =>
        {
            e.HasOne(s => s.User)
             .WithMany(u => u.Sessions)
             .HasForeignKey(s => s.UserId)
             .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<IpBlacklist>(e =>
        {
            e.HasIndex(b => b.IpAddress).IsUnique();
        });

        modelBuilder.Entity<IpLoginAttempt>(e =>
        {
            e.HasIndex(a => a.IpAddress);
            e.HasIndex(a => a.Timestamp);
        });

        modelBuilder.Entity<ServerFarm>(e =>
        {
            e.HasIndex(f => f.Name).IsUnique();
            e.HasMany(f => f.Servers)
             .WithOne(s => s.Farm)
             .HasForeignKey(s => s.FarmId)
             .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PublishedApp>(e =>
        {
            e.HasOne(a => a.Server)
             .WithMany(s => s.PublishedApps)
             .HasForeignKey(a => a.ServerId)
             .OnDelete(DeleteBehavior.SetNull);
        });
    }
}
