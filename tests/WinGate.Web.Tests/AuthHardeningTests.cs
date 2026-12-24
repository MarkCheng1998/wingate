using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using WinGate.Shared.Models;
using WinGate.Web.DTOs;
using WinGate.Web.Services;

namespace WinGate.Web.Tests;

public class AuthHardeningTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public AuthHardeningTests(TestWebApplicationFactory factory) => _factory = factory;

    private static string Sha256(string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

    private async Task<(AuthResponse Auth, User User)> RegisterAsync(HttpClient client)
    {
        var username = $"user_{Guid.NewGuid():N}"[..20];
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username,
            email = $"{username}@test.local",
            password = TestHelpers.UserPassword
        });
        response.EnsureSuccessStatusCode();
        var auth = (await response.Content.ReadFromJsonAsync<AuthResponse>())!;
        var user = await TestHelpers.WithDbAsync(_factory, db =>
            db.Users.AsNoTracking().SingleAsync(u => u.Username == username));
        return (auth, user);
    }

    [Fact]
    public async Task Login_AfterLockoutExpired_DoesNotImmediatelyRelock()
    {
        using var client = _factory.CreateClient();
        var (_, user) = await RegisterAsync(client);

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var tracked = await db.Users.SingleAsync(u => u.Id == user.Id);
            tracked.FailedLoginAttempts = 5;
            tracked.LockoutEnd = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        });

        var wrong = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = user.Username,
            password = "WrongPass1!"
        });
        Assert.Equal(HttpStatusCode.Unauthorized, wrong.StatusCode);

        var ok = await client.PostAsJsonAsync("/api/auth/login", new
        {
            username = user.Username,
            password = TestHelpers.UserPassword
        });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
    }

    [Fact]
    public async Task VerifyTwoFactor_RejectsEmailCodeForTotpUser_ButAcceptsTotp()
    {
        using var client = _factory.CreateClient();
        var (_, user) = await RegisterAsync(client);
        var secret = TotpService.GenerateSecret();
        var totp = TotpService.ComputeTotp(secret);
        var emailCode = totp == "123456" ? "654321" : "123456";

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var u = await db.Users.SingleAsync(x => x.Id == user.Id);
            u.TwoFactorEnabled = true;
            u.TwoFactorVerified = true;
            u.TwoFactorMethod = "Totp";
            u.TotpSecret = secret;
            db.EmailVerificationCodes.Add(new EmailVerificationCode
            {
                UserId = u.Id,
                CodeHash = Sha256(emailCode),
                ExpiresAt = DateTime.UtcNow.AddMinutes(5),
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        var viaEmail = await client.PostAsJsonAsync("/api/auth/verify-2fa", new
        {
            userId = user.Id,
            code = emailCode
        });
        Assert.Equal(HttpStatusCode.Unauthorized, viaEmail.StatusCode);

        var viaTotp = await client.PostAsJsonAsync("/api/auth/verify-2fa", new
        {
            userId = user.Id,
            code = TotpService.ComputeTotp(secret)
        });
        Assert.Equal(HttpStatusCode.OK, viaTotp.StatusCode);
    }

    [Fact]
    public async Task VerifyTwoFactor_RejectsDisabledUser()
    {
        using var client = _factory.CreateClient();
        var (_, user) = await RegisterAsync(client);
        const string code = "123456";

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var u = await db.Users.SingleAsync(x => x.Id == user.Id);
            u.TwoFactorEnabled = true;
            u.TwoFactorVerified = true;
            u.TwoFactorMethod = "Email";
            u.IsActive = false;
            db.EmailVerificationCodes.Add(new EmailVerificationCode
            {
                UserId = u.Id,
                CodeHash = Sha256(code),
                ExpiresAt = DateTime.UtcNow.AddMinutes(5),
                CreatedAt = DateTime.UtcNow
            });
            await db.SaveChangesAsync();
        });

        var response = await client.PostAsJsonAsync("/api/auth/verify-2fa", new
        {
            userId = user.Id,
            code
        });
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task VerifyTwoFactor_NullCode_ReturnsClientErrorNot500()
    {
        using var client = _factory.CreateClient();
        var (_, user) = await RegisterAsync(client);
        var secret = TotpService.GenerateSecret();

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var u = await db.Users.SingleAsync(x => x.Id == user.Id);
            u.TwoFactorEnabled = true;
            u.TwoFactorVerified = true;
            u.TwoFactorMethod = "Totp";
            u.TotpSecret = secret;
            await db.SaveChangesAsync();
        });

        var json = $"{{\"userId\":\"{user.Id}\",\"code\":null}}";
        var response = await client.PostAsync(
            "/api/auth/verify-2fa",
            new StringContent(json, Encoding.UTF8, "application/json"));

        Assert.True(
            response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.BadRequest,
            $"Expected 401/400, got {(int)response.StatusCode}");
    }

    [Fact]
    public void VerifyTotp_NullOrEmptyInputs_ReturnFalse()
    {
        var secret = TotpService.GenerateSecret();
        Assert.False(TotpService.VerifyTotp(secret, null));
        Assert.False(TotpService.VerifyTotp(secret, ""));
        Assert.False(TotpService.VerifyTotp(null, "123456"));
        Assert.False(TotpService.VerifyTotp("", "123456"));
    }

    [Fact]
    public async Task TotpSetup_Enable_AndLogin_RoundTrip()
    {
        using var client = _factory.CreateClient();
        var (auth, user) = await RegisterAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.Token);

        var setup = await client.GetFromJsonAsync<JsonElement>("/api/auth/2fa/setup");
        var secret = setup.GetProperty("secretKey").GetString()!;
        var enable = await client.PostAsJsonAsync("/api/auth/2fa/setup-totp", new
        {
            method = "Totp",
            code = TotpService.ComputeTotp(secret)
        });
        Assert.Equal(HttpStatusCode.OK, enable.StatusCode);

        using var anon = _factory.CreateClient();
        var login = await anon.PostAsJsonAsync("/api/auth/login", new
        {
            username = user.Username,
            password = TestHelpers.UserPassword
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        using var loginDoc = JsonDocument.Parse(await login.Content.ReadAsStringAsync());
        Assert.Equal("TwoFactorRequired", loginDoc.RootElement.GetProperty("error").GetString());
        var pendingId = loginDoc.RootElement.GetProperty("pendingUserId").GetGuid();

        var verify = await anon.PostAsJsonAsync("/api/auth/verify-2fa", new
        {
            userId = pendingId,
            code = TotpService.ComputeTotp(secret)
        });
        Assert.Equal(HttpStatusCode.OK, verify.StatusCode);
        var verified = await verify.Content.ReadFromJsonAsync<AuthResponse>();
        Assert.False(string.IsNullOrWhiteSpace(verified?.Token));
    }

    [Fact]
    public async Task AdminResetPassword_RejectsWeakPassword_AcceptsStrong()
    {
        using var anon = _factory.CreateClient();
        var (_, user) = await RegisterAsync(anon);
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var weak = await admin.PostAsJsonAsync($"/api/users/{user.Id}/reset-password", new
        {
            newPassword = "short"
        });
        Assert.Equal(HttpStatusCode.BadRequest, weak.StatusCode);

        var strong = await admin.PostAsJsonAsync($"/api/users/{user.Id}/reset-password", new
        {
            newPassword = "NewStrongPass1!"
        });
        Assert.Equal(HttpStatusCode.OK, strong.StatusCode);

        var login = await anon.PostAsJsonAsync("/api/auth/login", new
        {
            username = user.Username,
            password = "NewStrongPass1!"
        });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async Task Register_DuplicateUsernameOrEmail_Returns400()
    {
        using var client = _factory.CreateClient();
        var (_, user) = await RegisterAsync(client);

        var otherName = $"user_{Guid.NewGuid():N}"[..20];
        var dupName = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = user.Username,
            email = $"{otherName}@test.local",
            password = TestHelpers.UserPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupName.StatusCode);

        var dupEmail = await client.PostAsJsonAsync("/api/auth/register", new
        {
            username = otherName,
            email = user.Email,
            password = TestHelpers.UserPassword
        });
        Assert.Equal(HttpStatusCode.BadRequest, dupEmail.StatusCode);
    }

    [Fact]
    public async Task AuditQuery_InvalidPagination_IsClampedInsteadOf500()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var response = await admin.GetAsync("/api/audit?page=0&pageSize=0");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var pagination = doc.RootElement.GetProperty("pagination");
        Assert.Equal(1, pagination.GetProperty("page").GetInt32());
        Assert.Equal(1, pagination.GetProperty("pageSize").GetInt32());
    }

    [Fact]
    public async Task Farm_DuplicateNameOrInvalidMode_Returns400()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);
        var name = $"farm_{Guid.NewGuid():N}"[..20];

        var first = await admin.PostAsJsonAsync("/api/farms", new
        {
            name,
            description = "x",
            loadBalancingMode = "LeastSessions"
        });
        Assert.Equal(HttpStatusCode.Created, first.StatusCode);

        var duplicate = await admin.PostAsJsonAsync("/api/farms", new
        {
            name,
            description = "y",
            loadBalancingMode = "LeastSessions"
        });
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);

        var secondName = $"farm_{Guid.NewGuid():N}"[..20];
        var invalidMode = await admin.PostAsJsonAsync("/api/farms", new
        {
            name = secondName,
            loadBalancingMode = "Bogus"
        });
        Assert.Equal(HttpStatusCode.BadRequest, invalidMode.StatusCode);
    }

    [Fact]
    public async Task TwoFactorSetup_IsBlockedWhenAlreadyEnabled()
    {
        using var client = _factory.CreateClient();
        var (auth, user) = await RegisterAsync(client);
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.Token);

        await TestHelpers.WithDbAsync(_factory, async db =>
        {
            var u = await db.Users.SingleAsync(x => x.Id == user.Id);
            u.TwoFactorEnabled = true;
            u.TwoFactorVerified = true;
            u.TwoFactorMethod = "Email";
            await db.SaveChangesAsync();
        });

        var setup = await client.GetAsync("/api/auth/2fa/setup");
        Assert.Equal(HttpStatusCode.BadRequest, setup.StatusCode);

        var setupTotp = await client.PostAsJsonAsync("/api/auth/2fa/setup-totp", new
        {
            method = "Totp",
            code = "123456"
        });
        Assert.Equal(HttpStatusCode.BadRequest, setupTotp.StatusCode);

        var after = await TestHelpers.WithDbAsync(_factory, db =>
            db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id));
        Assert.Equal("Email", after.TwoFactorMethod);
        Assert.Null(after.TotpSecret);
    }
}
