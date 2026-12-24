using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using WinGate.Web.DTOs;

namespace WinGate.Web.Tests;

public class AdminAccessTests : IClassFixture<TestWebApplicationFactory>
{
    private readonly TestWebApplicationFactory _factory;

    public AdminAccessTests(TestWebApplicationFactory factory) => _factory = factory;

    [Fact]
    public async Task AdminSelfProtection_BlocksSelfDemoteDisableDelete()
    {
        using var admin = await TestHelpers.CreateAdminClientAsync(_factory);

        var demote = await admin.PutAsJsonAsync($"/api/users/{TestHelpers.AdminId}/role", new
        {
            role = "User"
        });
        Assert.Equal(HttpStatusCode.BadRequest, demote.StatusCode);

        var disable = await admin.PutAsJsonAsync($"/api/users/{TestHelpers.AdminId}/active", new
        {
            isActive = false
        });
        Assert.Equal(HttpStatusCode.BadRequest, disable.StatusCode);

        var delete = await admin.DeleteAsync($"/api/users/{TestHelpers.AdminId}");
        Assert.Equal(HttpStatusCode.BadRequest, delete.StatusCode);
    }

    [Fact]
    public async Task NormalUser_CannotAccessAdminEndpoints()
    {
        using var anon = _factory.CreateClient();
        var username = $"plain_{Guid.NewGuid():N}"[..20];
        var register = await anon.PostAsJsonAsync("/api/auth/register", new
        {
            username,
            email = $"{username}@test.local",
            password = TestHelpers.UserPassword
        });
        register.EnsureSuccessStatusCode();
        var auth = (await register.Content.ReadFromJsonAsync<AuthResponse>())!;

        using var user = _factory.CreateClient();
        user.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", auth.Token);

        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync("/api/apps", new
        {
            name = "x", displayName = "X", executablePath = "notepad.exe"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.PostAsJsonAsync("/api/servers", new
        {
            hostname = "H", ipAddress = "10.0.0.1"
        })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/users")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/audit")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/farms")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/security/blacklist")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/api/health")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.GetAsync("/metrics")).StatusCode);
    }
}
