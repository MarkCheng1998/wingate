namespace WinGate.Web.DTOs;

public record UserResponse(
    Guid Id,
    string Username,
    string Email,
    string Role,
    bool IsActive,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    int MaxSessions
);

public record UpdateUserRoleRequest(string Role);
public record UpdateUserActiveRequest(bool IsActive);
public record UpdateUserSessionsRequest(int MaxSessions);
public record ResetPasswordRequest(string NewPassword);
