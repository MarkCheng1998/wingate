using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using WinGate.Shared;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.DTOs;

namespace WinGate.Web.Services;

public class AuthService
{
    private readonly AppDbContext _db;
    private readonly IConfiguration _config;
    private readonly string _jwtKey;
    private readonly EmailService _email;

    private const int MaxFailedAttempts = 5;
    private const int LockoutMinutes = 15;

    public AuthService(AppDbContext db, IConfiguration config, IHostEnvironment environment, EmailService email)
    {
        _db = db;
        _config = config;
        _email = email;
        _jwtKey = JwtKeyProvider.Resolve(config["Jwt:Key"], environment.IsProduction());
    }

    public async Task<LoginResult> LoginAsync(LoginRequest request)
    {
        var user = await _db.Users.FirstOrDefaultAsync(
            u => u.Username == request.Username);

        // User not found — treat as invalid credentials (don't reveal existence)
        if (user == null)
            return new LoginResult(null, LoginError.InvalidCredentials);

        // Check if disabled
        if (!user.IsActive)
            return new LoginResult(null, LoginError.AccountDisabled);

        // Check lockout
        if (user.LockoutEnd.HasValue)
        {
            if (user.LockoutEnd.Value > DateTime.UtcNow)
                return new LoginResult(null, LoginError.AccountLocked, user.LockoutEnd.Value);

            // 锁定期已过：重置失败计数，避免下一次输错立即再次锁定。
            user.LockoutEnd = null;
            user.FailedLoginAttempts = 0;
        }

        // Verify password
        if (!BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            user.FailedLoginAttempts++;

            if (user.FailedLoginAttempts >= MaxFailedAttempts)
            {
                user.LockoutEnd = DateTime.UtcNow.AddMinutes(LockoutMinutes);
                await _db.SaveChangesAsync();
                return new LoginResult(null, LoginError.AccountLocked, user.LockoutEnd.Value);
            }

            await _db.SaveChangesAsync();
            return new LoginResult(null, LoginError.InvalidCredentials);
        }

        // Success — check 2FA
        if (user.TwoFactorEnabled && user.TwoFactorVerified)
        {
            return new LoginResult(null, LoginError.TwoFactorRequired, PendingUserId: user.Id);
        }

        // Reset counters
        user.FailedLoginAttempts = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return new LoginResult(GenerateToken(user), null);
    }

    public async Task<AuthResponse> RegisterAsync(RegisterRequest request)
    {
        // Validate password strength
        var passwordError = ValidatePasswordStrength(request.Password);
        if (passwordError != null)
            throw new ArgumentException(passwordError);

        if (string.IsNullOrWhiteSpace(request.Username) || string.IsNullOrWhiteSpace(request.Email))
            throw new ArgumentException("用户名和邮箱不能为空");

        var username = request.Username.Trim();
        var email = request.Email.Trim();
        if (await _db.Users.AnyAsync(u => u.Username == username))
            throw new ArgumentException("用户名已存在");
        if (await _db.Users.AnyAsync(u => u.Email == email))
            throw new ArgumentException("邮箱已被注册");

        var user = new User
        {
            Username = username,
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Role = "User"
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return GenerateToken(user);
    }

    /// <summary>
    /// Validate password meets minimum strength requirements.
    /// Returns null if valid, or an error message string.
    /// </summary>
    public static string? ValidatePasswordStrength(string password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
            return "密码长度至少 8 位";

        if (!Regex.IsMatch(password, @"[A-Z]"))
            return "密码必须包含至少一个大写字母";

        if (!Regex.IsMatch(password, @"[a-z]"))
            return "密码必须包含至少一个小写字母";

        if (!Regex.IsMatch(password, @"[0-9]"))
            return "密码必须包含至少一个数字";

        return null;
    }

    /// <summary>
    /// Change the password for the specified user. Validates old password and new password strength.
    /// Returns null on success, or an error message string.
    /// </summary>
    public async Task<string?> ChangePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return "用户不存在";

        if (!BCrypt.Net.BCrypt.Verify(currentPassword, user.PasswordHash))
            return "当前密码错误";

        var strengthError = ValidatePasswordStrength(newPassword);
        if (strengthError != null) return strengthError;

        user.PasswordHash = BCrypt.Net.BCrypt.HashPassword(newPassword);
        await _db.SaveChangesAsync();
        return null;
    }

    public async Task<LoginResult> VerifyTwoFactorAsync(Guid userId, string code)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || !user.IsActive) return new LoginResult(null, LoginError.InvalidCredentials);
        if (!user.TwoFactorEnabled || !user.TwoFactorVerified)
            return new LoginResult(null, LoginError.InvalidCredentials);

        bool valid = user.TwoFactorMethod switch
        {
            "Totp" => TotpService.VerifyTotp(user.TotpSecret!, code),
            "Email" => await _email.VerifyCodeAsync(userId, code),
            _ => false
        };

        if (!valid)
            return new LoginResult(null, LoginError.InvalidCredentials);

        user.FailedLoginAttempts = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return new LoginResult(GenerateToken(user), null);
    }

    public async Task<LoginResult> VerifyTwoFactorEmailAsync(Guid userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null || !user.IsActive) return new LoginResult(null, LoginError.InvalidCredentials);
        if (!user.TwoFactorEnabled || !user.TwoFactorVerified || user.TwoFactorMethod != "Email")
            return new LoginResult(null, LoginError.InvalidCredentials);

        user.FailedLoginAttempts = 0;
        user.LockoutEnd = null;
        user.LastLoginAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();

        return new LoginResult(GenerateToken(user), null);
    }

    public async Task<User?> GetUserByIdAsync(Guid userId)
    {
        return await _db.Users.FindAsync(userId);
    }

    public async Task<bool> SetTwoFactorMethodAsync(Guid userId, string method)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return false;

        user.TwoFactorMethod = method;
        user.TwoFactorEnabled = true;
        user.TwoFactorVerified = true;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> SetTotpSecretAsync(Guid userId, string secret)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return false;

        user.TotpSecret = secret;
        user.TwoFactorMethod = "Totp";
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> DisableTwoFactorAsync(Guid userId)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return false;

        user.TwoFactorEnabled = false;
        user.TwoFactorVerified = false;
        user.TotpSecret = null;
        user.TwoFactorMethod = null;
        await _db.SaveChangesAsync();
        return true;
    }

    public async Task<bool> EnableTwoFactorAsync(Guid userId, string method)
    {
        var user = await _db.Users.FindAsync(userId);
        if (user == null) return false;

        user.TwoFactorEnabled = true;
        user.TwoFactorVerified = true;
        user.TwoFactorMethod = method;
        await _db.SaveChangesAsync();
        return true;
    }

    private AuthResponse GenerateToken(User user)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Username),
            new Claim(ClaimTypes.Role, user.Role),
            new Claim("maxSessions", user.MaxSessions.ToString())
        };

        var expiresAt = DateTime.UtcNow.AddHours(8);
        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "WinGate",
            audience: _config["Jwt:Audience"] ?? "WinGate",
            claims: claims,
            expires: expiresAt,
            signingCredentials: creds);

        return new AuthResponse(
            new JwtSecurityTokenHandler().WriteToken(token),
            expiresAt,
            user.Username,
            user.Role);
    }
}
