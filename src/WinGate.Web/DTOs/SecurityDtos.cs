namespace WinGate.Web.DTOs;

public record AddBlacklistRequest(string IpAddress, string? Reason = null, int? BlockDurationMinutes = null);

public record BlacklistEntryResponse(
    Guid Id,
    string IpAddress,
    string? Reason,
    bool IsAutoBlocked,
    DateTime CreatedAt,
    DateTime? ExpiresAt,
    int FailedAttemptCount
);

public record IpSecurityStatusResponse(
    bool IsBlocked,
    int RecentFailedAttempts,
    DateTime? BlockExpiresAt
);
