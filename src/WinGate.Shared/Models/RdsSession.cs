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
    /// <summary>网关隧道关联的 connectionId，用于管理员强制关闭实时连接。</summary>
    public string? ConnectionId { get; set; }
    /// <summary>网关最近一次心跳时间，用于崩溃/断网后的租约超时回收。</summary>
    public DateTime? LastSeenAt { get; set; }
    public long BytesSent { get; set; }
    public long BytesReceived { get; set; }
    public bool PrintingEnabled { get; set; } = false;
    public string? PrinterName { get; set; }

    public User? User { get; set; }
    public RdsServer? Server { get; set; }
    public PublishedApp? PublishedApp { get; set; }
}
