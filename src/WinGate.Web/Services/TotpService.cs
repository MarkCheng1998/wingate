using System.Security.Cryptography;
using System.Text;

namespace WinGate.Web.Services;

public class TotpService
{
    private const string Base32Chars = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";

    public static string GenerateSecret()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        return Base32Encode(bytes);
    }

    public static string ComputeTotp(string base32Secret, DateTime? timestamp = null)
    {
        var key = Base32Decode(base32Secret);
        var counter = (long)((timestamp ?? DateTime.UtcNow) - DateTime.UnixEpoch).TotalSeconds / 30;
        var counterBytes = new byte[8];
        for (var i = 7; i >= 0; i--)
        {
            counterBytes[i] = (byte)counter;
            counter >>= 8;
        }

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counterBytes);
        var offset = hash[^1] & 0x0F;
        var code = ((hash[offset] & 0x7F) << 24)
                 | ((hash[offset + 1] & 0xFF) << 16)
                 | ((hash[offset + 2] & 0xFF) << 8)
                 | (hash[offset + 3] & 0xFF);

        return (code % 1_000_000).ToString("D6");
    }

    public static bool VerifyTotp(string? base32Secret, string? code, int windowSize = 1)
    {
        if (string.IsNullOrWhiteSpace(base32Secret) || string.IsNullOrWhiteSpace(code) || code.Length != 6)
            return false;

        for (var i = -windowSize; i <= windowSize; i++)
        {
            var expected = ComputeTotp(base32Secret, DateTime.UtcNow.AddSeconds(i * 30));
            if (ConstantTimeEquals(code, expected))
                return true;
        }

        return false;
    }

    public static string GenerateOtpAuthUri(string secret, string username, string issuer = "WinGate")
    {
        var encodedIssuer = Uri.EscapeDataString(issuer);
        var encodedUsername = Uri.EscapeDataString(username);
        return $"otpauth://totp/{encodedIssuer}:{encodedUsername}?secret={secret}&issuer={encodedIssuer}&algorithm=SHA1&digits=6&period=30";
    }

    private static string Base32Encode(byte[] data)
    {
        var result = new StringBuilder();
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var b in data)
        {
            buffer = (buffer << 8) | b;
            bitsLeft += 8;

            while (bitsLeft >= 5)
            {
                bitsLeft -= 5;
                result.Append(Base32Chars[(buffer >> bitsLeft) & 0x1F]);
            }
        }

        if (bitsLeft > 0)
            result.Append(Base32Chars[(buffer << (5 - bitsLeft)) & 0x1F]);

        return result.ToString();
    }

    private static byte[] Base32Decode(string base32)
    {
        base32 = base32.TrimEnd('=').ToUpperInvariant();
        var result = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var c in base32)
        {
            var value = Base32Chars.IndexOf(c);
            if (value < 0) continue;

            buffer = (buffer << 5) | value;
            bitsLeft += 5;

            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                result.Add((byte)(buffer >> bitsLeft));
            }
        }

        return result.ToArray();
    }

    private static bool ConstantTimeEquals(string a, string b)
    {
        if (a.Length != b.Length) return false;
        var diff = 0;
        for (var i = 0; i < a.Length; i++)
            diff |= a[i] ^ b[i];
        return diff == 0;
    }
}
