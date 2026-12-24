namespace WinGate.Shared.Models;

/// <summary>
/// Email 2FA 一次性验证码。存数据库而非进程内字典，
/// 使发码与校验落到不同 Web 实例时依然有效。
/// </summary>
public class EmailVerificationCode
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid UserId { get; set; }
    /// <summary>验证码的 SHA256 哈希，库里不存明文。</summary>
    public string CodeHash { get; set; } = string.Empty;
    public DateTime ExpiresAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public int Attempts { get; set; }
}
