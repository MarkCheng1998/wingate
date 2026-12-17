using System.Collections.Concurrent;
using System.Net;
using System.Net.Mail;

namespace WinGate.Web.Services;

public class EmailService
{
    private readonly IConfiguration _config;
    private readonly ConcurrentDictionary<Guid, (string Code, DateTime ExpiresAt)> _otpStore = new();

    public EmailService(IConfiguration config) => _config = config;

    public async Task SendTwoFactorCodeAsync(string email, Guid userId)
    {
        var code = Random.Shared.Next(100000, 999999).ToString();
        _otpStore[userId] = (code, DateTime.UtcNow.AddMinutes(5));

        var host = _config["Smtp:Host"];
        if (string.IsNullOrEmpty(host)) return; // SMTP not configured, skip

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

    public bool VerifyCode(Guid userId, string code)
    {
        if (!_otpStore.TryGetValue(userId, out var entry)) return false;
        if (DateTime.UtcNow > entry.ExpiresAt)
        {
            _otpStore.TryRemove(userId, out _);
            return false;
        }
        if (entry.Code != code) return false;
        _otpStore.TryRemove(userId, out _);
        return true;
    }
}
