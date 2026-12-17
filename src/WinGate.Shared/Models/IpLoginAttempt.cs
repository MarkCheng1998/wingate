namespace WinGate.Shared.Models;

public class IpLoginAttempt
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string IpAddress { get; set; } = string.Empty;
    public string? Username { get; set; }
    public bool IsSuccessful { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
