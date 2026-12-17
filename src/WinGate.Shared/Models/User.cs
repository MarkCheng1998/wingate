namespace WinGate.Shared.Models;

public class User
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Username { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public string Role { get; set; } = "User";
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? LastLoginAt { get; set; }
    public int MaxSessions { get; set; } = 1;
    public int FailedLoginAttempts { get; set; } = 0;
    public DateTime? LockoutEnd { get; set; }
    public bool TwoFactorEnabled { get; set; } = false;
    public string? TotpSecret { get; set; }
    public string? TwoFactorMethod { get; set; }
    public bool TwoFactorVerified { get; set; } = false;

    public ICollection<RdsSession> Sessions { get; set; } = new List<RdsSession>();
}
