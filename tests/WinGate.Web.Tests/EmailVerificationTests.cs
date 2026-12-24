using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinGate.Shared.Models;
using WinGate.Web.Data;
using WinGate.Web.Services;

namespace WinGate.Web.Tests;

public class EmailVerificationTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public EmailVerificationTests(TestWebApplicationFactory factory) => _factory = factory;

    private static string Sha256(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private async Task<Guid> SeedCodeAsync(
        string code,
        DateTime expiresAt,
        int attempts = 0)
    {
        var userId = Guid.NewGuid();
        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            db.EmailVerificationCodes.Add(new EmailVerificationCode
            {
                UserId = userId,
                CodeHash = Sha256(code),
                ExpiresAt = expiresAt,
                CreatedAt = DateTime.UtcNow,
                Attempts = attempts
            });
            await db.SaveChangesAsync();
        });
        return userId;
    }

    private async Task<bool> VerifyAsync(Guid userId, string code)
    {
        using var scope = _factory.Services.CreateScope();
        var email = scope.ServiceProvider.GetRequiredService<EmailService>();
        return await email.VerifyCodeAsync(userId, code);
    }

    [Fact]
    public async Task VerifyCode_IsOneTimeUse()
    {
        var userId = await SeedCodeAsync("123456", DateTime.UtcNow.AddMinutes(5));

        Assert.True(await VerifyAsync(userId, "123456"));
        Assert.False(await VerifyAsync(userId, "123456"));
    }

    [Fact]
    public async Task VerifyCode_ExpiredCode_IsRejectedAndRemoved()
    {
        var userId = await SeedCodeAsync("654321", DateTime.UtcNow.AddMinutes(-1));

        Assert.False(await VerifyAsync(userId, "654321"));
        var remaining = await TestHelpers.WithDbAsync(_factory, db =>
            db.EmailVerificationCodes.CountAsync(c => c.UserId == userId));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task VerifyCode_FiveWrongAttempts_InvalidateCode()
    {
        var userId = await SeedCodeAsync("111111", DateTime.UtcNow.AddMinutes(5));

        for (var i = 0; i < 5; i++)
            Assert.False(await VerifyAsync(userId, "000000"));

        Assert.False(await VerifyAsync(userId, "111111"));
        var remaining = await TestHelpers.WithDbAsync(_factory, db =>
            db.EmailVerificationCodes.CountAsync(c => c.UserId == userId));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task SendCode_PersistsHashedCodeWithExpiry()
    {
        var userId = Guid.NewGuid();
        using (var scope = _factory.Services.CreateScope())
        {
            var email = scope.ServiceProvider.GetRequiredService<EmailService>();
            await email.SendTwoFactorCodeAsync("test@example.com", userId);
        }

        var stored = await TestHelpers.WithDbAsync(_factory, db =>
            db.EmailVerificationCodes.SingleAsync(c => c.UserId == userId));
        Assert.Equal(64, stored.CodeHash.Length);
        Assert.True(stored.ExpiresAt > DateTime.UtcNow);
        Assert.DoesNotContain("-", stored.CodeHash);
    }
}
