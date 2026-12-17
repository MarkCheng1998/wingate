namespace WinGate.Shared;

/// <summary>
/// 统一的 JWT 签名密钥解析入口。Web API 与 Gateway 必须拿到同一个 key，
/// 否则 Gateway 校验票据会全部 401。所有签发/校验点都从这里取 key，
/// 杜绝各处散落的硬编码 fallback 导致密钥不一致或上线后仍用公开占位符。
/// </summary>
public static class JwtKeyProvider
{
    /// <summary>仓库中用于本地开发的占位密钥（公开值，不可用于生产）。</summary>
    public const string PlaceholderKey = "WinGateSecretKey-MinLen32Chars-ChangeMe!";

    private const string ConfigKey = "Jwt:Key";

    /// <summary>
    /// 解析签名密钥。规则：
    /// 1. 未配置或显式留空 → 回退到占位符（仅开发可用）；
    /// 2. 占位符 + 生产环境 → 抛异常 fail-fast，拒绝带公开密钥启动；
    /// 3. 生产环境密钥长度不足 32 字符 → 同样 fail-fast；
    /// 4. 正常配置 → 原样返回。
    /// </summary>
    public static string Resolve(string? configuredKey, bool isProduction)
    {
        var key = configuredKey;
        var usingPlaceholder = string.IsNullOrWhiteSpace(key) || key == PlaceholderKey;

        if (isProduction && usingPlaceholder)
        {
            throw new InvalidOperationException(
                $"生产环境拒绝使用默认 JWT 密钥。请通过环境变量 Jwt__Key 或配置 {ConfigKey} 设置至少 32 字符的强随机密钥。");
        }

        if (isProduction && !usingPlaceholder && key!.Length < 32)
        {
            throw new InvalidOperationException(
                $"{ConfigKey} 长度不足 32 字符，无法满足 HS256 的密钥强度要求。");
        }

        return usingPlaceholder ? PlaceholderKey : key!;
    }
}
