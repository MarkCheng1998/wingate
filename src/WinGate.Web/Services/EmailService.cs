using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.Data;

namespace WinGate.Web.Services;

/// <summary>
/// Email 2FA 验证码服务。
/// OTP 存数据库（仅保存 SHA256 哈希），发码与校验可落在任意 Web 实例，
/// 修复了原 ConcurrentDictionary 进程内存储导致的多实例随机失效。
/// </summary>
public class EmailService
{
    private const int MaxAttempts = 5;
    private static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);

    private readonly IConfiguration _config;
    private readonly AppDbContext _db;
    private readonly ILogger<EmailService> _logger;

    public EmailService(IConfiguration config, AppDbContext db, ILogger<EmailService> logger)
    {
        _config = config;
        _db = db;
        _logger = logger;
    }

    public async Task SendTwoFactorCodeAsync(string email, Guid userId)
    {
        var code = Random.Shared.Next(100000, 999999).ToString();

        // 同一用户只保留最新验证码，并清掉历史记录。
        var stale = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId)
            .ToListAsync();
        _db.EmailVerificationCodes.RemoveRange(stale);

        _db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            UserId = userId,
            CodeHash = HashCode(code),
            ExpiresAt = DateTime.UtcNow.Add(CodeLifetime),
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();

        var host = _config["Smtp:Host"];
        if (string.IsNullOrEmpty(host))
        {
            // 开发/未配置 SMTP 时把验证码写进日志，避免功能完全不可用。
            _logger.LogWarning("SMTP not configured. 2FA code for {Email} is {Code}", email, code);
            return;
        }

        using var smtp = new SmtpClient(host, int.Parse(_config["Smtp:Port"] ?? "587"));
        smtp.EnableSsl = true;
        smtp.Credentials = new NetworkCredential(
            _config["Smtp:Username"],
            _config["Smtp:Password"]);

        var message = new MailMessage
        {
            From = new MailAddress(_config["Smtp:From"] ?? "noreply@wingate.local"),
            Subject = "WinGate 双因子认证验证码",
            Body = $"您的验证码是：{code}\n有效期 5 分钟。",
            IsBodyHtml = false
        };
        message.To.Add(email);

        await smtp.SendMailAsync(message);
    }

    public async Task<bool> VerifyCodeAsync(Guid userId, string code)
    {
        if (string.IsNullOrWhiteSpace(code)) return false;

        var entry = await _db.EmailVerificationCodes
            .Where(c => c.UserId == userId)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync();

        if (entry == null) return false;

        if (entry.ExpiresAt <= DateTime.UtcNow)
        {
            _db.EmailVerificationCodes.Remove(entry);
            await _db.SaveChangesAsync();
            return false;
        }

        if (entry.Attempts >= MaxAttempts)
        {
            _db.EmailVerificationCodes.Remove(entry);
            await _db.SaveChangesAsync();
            return false;
        }

        if (!CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(entry.CodeHash),
                Encoding.UTF8.GetBytes(HashCode(code))))
        {
            entry.Attempts++;
            await _db.SaveChangesAsync();
            return false;
        }

        // 一次性消费
        _db.EmailVerificationCodes.Remove(entry);
        await _db.SaveChangesAsync();
        return true;
    }

    private static string HashCode(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));
}
