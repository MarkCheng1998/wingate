namespace WinGate.Shared.Models;

public class IpBlacklist
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string IpAddress { get; set; } = string.Empty;
    public string? Reason { get; set; }
    public bool IsAutoBlocked { get; set; } = false;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ExpiresAt { get; set; }
    public int FailedAttemptCount { get; set; } = 0;
}
