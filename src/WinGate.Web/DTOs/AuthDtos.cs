namespace WinGate.Web.DTOs;

public record LoginRequest(string Username, string Password);
public record RegisterRequest(string Username, string Email, string Password);
public record AuthResponse(string Token, DateTime ExpiresAt, string Username, string Role);

public enum LoginError
{
    InvalidCredentials,
    AccountLocked,
    AccountDisabled,
    TwoFactorRequired
}

public record LoginResult(AuthResponse? Response, LoginError? Error, DateTime? LockedUntil = null, Guid? PendingUserId = null);
public record ChangePasswordRequest(string CurrentPassword, string NewPassword);

public record TwoFactorSetupResponse(string SecretKey, string ManualEntryKey, string OtpAuthUri);
public record EnableTwoFactorRequest(string Method, string Code);
public record DisableTwoFactorRequest(string Code);
public record VerifyTwoFactorRequest(Guid UserId, string Code);
