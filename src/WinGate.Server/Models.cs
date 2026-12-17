namespace WinGate.Server;

public class RdsSessionInfo
{
    public int SessionId { get; set; }
    public string Username { get; set; } = string.Empty;
    public string State { get; set; } = string.Empty;
    public string ClientName { get; set; } = string.Empty;
    public DateTime? ConnectTime { get; set; }
    public TimeSpan IdleTime { get; set; }
}

public class ServerMetrics
{
    public int TotalSessions { get; set; }
    public int ActiveSessions { get; set; }
    public int DisconnectedSessions { get; set; }
    public DateTime Timestamp { get; set; }
}
