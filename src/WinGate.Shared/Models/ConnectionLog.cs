namespace WinGate.Shared.Models;

public class ConnectionLog
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid? UserId { get; set; }
    public string Event { get; set; } = string.Empty;
    public string Details { get; set; } = string.Empty;
    public string IpAddress { get; set; } = string.Empty;
    public bool IsSuccessful { get; set; } = true;
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
}
