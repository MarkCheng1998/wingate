using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly AuditService _audit;
    private readonly FeishuNotificationService _notifier;
    private readonly IpSecurityService _ipSecurity;
    private readonly EmailService _email;
    private readonly IConfiguration _config;

    public AuthController(AuthService auth, AuditService audit, FeishuNotificationService notifier, IpSecurityService ipSecurity, EmailService email, IConfiguration config)
    {
        _auth = auth;
        _audit = audit;
        _notifier = notifier;
        _ipSecurity = ipSecurity;
        _email = email;
        _config = config;
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        var clientIp = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
        var result = await _auth.LoginAsync(request);

        if (result.Response is not null)
        {
            await _ipSecurity.RecordAttemptAsync(clientIp, request.Username, true);
            await _audit.LogAsync("User.Login", $"User '{request.Username}' logged in");
            return Ok(result.Response);
        }

        await _ipSecurity.RecordAttemptAsync(clientIp, request.Username, false);
        await _ipSecurity.CheckAndAutoBlockAsync(clientIp);

        // Handle different error types
        if (result.Error == LoginError.AccountLocked)
        {
            _ = _notifier.SendAlertAsync(
                "账户锁定", $"用户 **{request.Username}** 因多次登录失败被锁定。\n锁定至：{result.LockedUntil:yyyy-MM-dd HH:mm:ss}", AlertLevel.Warning);
        }

        // P0: 2FA 登录需要在此公开端点主动发码。
        // 之前只有 /api/auth/2fa/send-email 会发码，但它带 [Authorize]，
        // 而待验证用户此时尚无 token —— 邮箱 2FA 用户永远拿不到验证码。
        // 走到这里说明用户名+密码已通过校验，给本人邮箱发码不构成越权。
        if (result.Error == LoginError.TwoFactorRequired && result.PendingUserId.HasValue)
        {
            var pendingUser = await _auth.GetUserByIdAsync(result.PendingUserId.Value);
            var method = pendingUser?.TwoFactorMethod ?? "Totp";
            if (method == "Email" && pendingUser != null)
            {
                await _email.SendTwoFactorCodeAsync(pendingUser.Email, pendingUser.Id);
            }

            return Ok(new
            {
                error = "TwoFactorRequired",
                pendingUserId = result.PendingUserId,
                method,
                message = "需要双因子认证验证"
            });
        }

        return result.Error switch
        {
            LoginError.AccountLocked => StatusCode(429, new
            {
                error = "账户已锁定",
                lockedUntil = result.LockedUntil,
                message = $"登录失败次数过多，账户已锁定至 {result.LockedUntil:HH:mm:ss}。请 15 分钟后重试。"
            }),

            LoginError.AccountDisabled => StatusCode(403, new
            {
                error = "账户已禁用",
                message = "该账户已被管理员禁用，请联系管理员。"
            }),

            _ => Unauthorized(new { error = "用户名或密码错误" })
        };
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        // 默认关闭匿名注册：用户由管理员创建。需要自注册时显式设置 Register:Enabled=true。
        if (!_config.GetValue<bool>("Register:Enabled"))
            return NotFound(new { error = "注册未开放" });

        try
        {
            var result = await _auth.RegisterAsync(request);
            await _audit.LogAsync("User.Register", $"New user '{request.Username}' registered");
            return Ok(result);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    /// <summary>
    /// 当前登录用户的权威身份信息。前端 UI 角色判定以此为准，
    /// localStorage 仅用于首屏兜底，不再作为权限依据。
    /// </summary>
    [HttpGet("me")]
    [Authorize]
    public IActionResult GetCurrentUser()
    {
        return Ok(new
        {
            id = User.FindFirstValue(ClaimTypes.NameIdentifier),
            username = User.FindFirstValue(ClaimTypes.Name) ?? "",
            role = User.FindFirstValue(ClaimTypes.Role) ?? "User"
        });
    }

    [HttpPost("change-password")]
    [Authorize]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var error = await _auth.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword);

        if (error != null)
            return BadRequest(new { error });

        await _audit.LogAsync("User.PasswordChange", "User changed own password");
        return Ok(new { message = "密码已修改" });
    }

    [HttpPost("verify-2fa")]
    public async Task<IActionResult> VerifyTwoFactor([FromBody] VerifyTwoFactorRequest request)
    {
        // Try Email code first
        if (await _email.VerifyCodeAsync(request.UserId, request.Code))
        {
            var emailResult = await _auth.VerifyTwoFactorEmailAsync(request.UserId);
            if (emailResult.Response is not null)
            {
                await _audit.LogAsync("User.2FaVerify", "Email two-factor verification successful");
                return Ok(emailResult.Response);
            }
        }

        // Try TOTP
        var result = await _auth.VerifyTwoFactorAsync(request.UserId, request.Code);
        if (result.Response is not null)
        {
            await _audit.LogAsync("User.2FaVerify", "TOTP two-factor verification successful");
            return Ok(result.Response);
        }

        return Unauthorized(new { error = "验证码错误或已过期" });
    }

    [HttpGet("2fa/setup")]
    [Authorize]
    public async Task<IActionResult> GetTwoFactorSetup()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _auth.GetUserByIdAsync(userId);
        if (user == null) return NotFound();
        if (user.TwoFactorEnabled && user.TwoFactorVerified)
            return BadRequest(new { error = "已启用双因子认证，请先禁用后再重新设置" });

        var secret = TotpService.GenerateSecret();
        await _auth.SetTotpSecretAsync(userId, secret); // Save secret so user can verify later

        var uri = TotpService.GenerateOtpAuthUri(secret, user.Username);

        return Ok(new TwoFactorSetupResponse(
            SecretKey: secret,
            ManualEntryKey: FormatKeyForDisplay(secret),
            OtpAuthUri: uri
        ));
    }

    [HttpPost("2fa/enable")]
    [Authorize]
    public async Task<IActionResult> EnableTwoFactor([FromBody] EnableTwoFactorRequest request)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        if (request.Method == "Email")
        {
            if (!await _email.VerifyCodeAsync(userId, request.Code))
                return BadRequest(new { error = "邮箱验证码错误或已过期" });

            var ok = await _auth.SetTwoFactorMethodAsync(userId, "Email");
            if (!ok) return NotFound();

            await _audit.LogAsync("User.2FaEnable", "Enabled Email 2FA");
            return Ok(new { message = "双因子认证已启用" });
        }

        return BadRequest(new { error = "不支持的认证方式。TOTP 请使用 /api/auth/2fa/setup-totp" });
    }

    [HttpPost("2fa/disable")]
    [Authorize]
    public async Task<IActionResult> DisableTwoFactor([FromBody] DisableTwoFactorRequest request)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _auth.GetUserByIdAsync(userId);
        if (user == null) return NotFound();

        // Verify code before disabling
        bool valid = user.TwoFactorMethod switch
        {
            "Totp" => TotpService.VerifyTotp(user.TotpSecret!, request.Code),
            "Email" => await _email.VerifyCodeAsync(userId, request.Code),
            _ => false
        };

        if (!valid)
            return BadRequest(new { error = "验证码错误" });

        var ok = await _auth.DisableTwoFactorAsync(userId);
        if (!ok) return NotFound();

        await _audit.LogAsync("User.2FaDisable", "Disabled 2FA");
        return Ok(new { message = "双因子认证已禁用" });
    }

    [HttpPost("2fa/send-email")]
    [Authorize]
    public async Task<IActionResult> SendEmailCode()
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _auth.GetUserByIdAsync(userId);
        if (user == null) return NotFound();

        await _email.SendTwoFactorCodeAsync(user.Email, userId);
        return Ok(new { message = "验证码已发送到您的邮箱" });
    }

    [HttpPost("2fa/setup-totp")]
    [Authorize]
    public async Task<IActionResult> SetupTotp([FromBody] EnableTwoFactorRequest request)
    {
        var userId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var user = await _auth.GetUserByIdAsync(userId);
        if (user == null) return NotFound();
        if (user.TwoFactorEnabled && user.TwoFactorVerified)
            return BadRequest(new { error = "已启用双因子认证，请先禁用后再重新设置" });

        // User provides the secret key from setup, we verify their code
        if (string.IsNullOrEmpty(user.TotpSecret))
            return BadRequest(new { error = "请先调用 /api/auth/2fa/setup 获取密钥" });

        if (!TotpService.VerifyTotp(user.TotpSecret, request.Code))
            return BadRequest(new { error = "TOTP 验证码错误" });

        var ok = await _auth.EnableTwoFactorAsync(userId, "Totp");
        if (!ok) return NotFound();

        await _audit.LogAsync("User.2FaEnable", "Enabled TOTP 2FA");
        return Ok(new { message = "TOTP 双因子认证已启用" });
    }

    private static string FormatKeyForDisplay(string base32)
    {
        var result = "";
        for (var i = 0; i < base32.Length; i += 4)
            result += base32.Substring(i, Math.Min(4, base32.Length - i)) + " ";
        return result.Trim();
    }
}
