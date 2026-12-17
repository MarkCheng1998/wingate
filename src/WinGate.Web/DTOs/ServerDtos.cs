namespace WinGate.Web.DTOs;

// ── RDS Servers ──
public record CreateServerRequest(
    string Hostname,
    string IpAddress,
    int Port = 3389,
    int MaxSessions = 50,
    Guid? FarmId = null,
    int Weight = 1
);

public record UpdateServerRequest(
    string? Hostname = null,
    string? IpAddress = null,
    int? Port = null,
    int? MaxSessions = null,
    string? Status = null,
    Guid? FarmId = null,
    int? Weight = null
);

public record ServerResponse(
    Guid Id,
    string Hostname,
    string IpAddress,
    int Port,
    int MaxSessions,
    int CurrentSessions,
    string Status,
    DateTime? LastHeartbeat,
    DateTime CreatedAt,
    Guid? FarmId = null,
    string? FarmName = null,
    int Weight = 1
);

public record ServerMetricsResponse(
    int TotalSessions,
    int ActiveSessions,
    int DisconnectedSessions,
    DateTime Timestamp
);
