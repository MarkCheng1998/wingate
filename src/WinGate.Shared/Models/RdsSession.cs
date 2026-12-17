namespace WinGate.Shared.Models;

public class RdsSession
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    public Guid? ServerId { get; set; }
    public Guid? PublishedAppId { get; set; }
    public int RdsSessionId { get; set; }
    public string State { get; set; } = "Active";
    public string ClientIp { get; set; } = string.Empty;
    public string ClientHostname { get; set; } = string.Empty;
    public DateTime ConnectedAt { get; set; } = DateTime.UtcNow;
    public DateTime? DisconnectedAt { get; set; }
    public long BytesSent { get; set; }
    public long BytesReceived { get; set; }
    public bool PrintingEnabled { get; set; } = false;
    public string? PrinterName { get; set; }

    public User? User { get; set; }
    public RdsServer? Server { get; set; }
    public PublishedApp? PublishedApp { get; set; }
}
