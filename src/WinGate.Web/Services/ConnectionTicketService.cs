using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using WinGate.Shared;

namespace WinGate.Web.Services;

/// <summary>
/// Issues short-lived, signed tickets used solely to authenticate a Guacamole
/// WebSocket handshake at the Gateway.
///
/// Why a separate ticket instead of reusing the 8-hour login JWT?
/// The Guacamole JS tunnel (WebSocketTunnel) only accepts a URL — it cannot set
/// custom headers or subprotocols. The only channel left is the query string,
/// which reverse proxies and browsers routinely log. Putting a full-privilege
/// 8-hour token there is a serious leak. A 2-minute, gateway-audience-only,
/// single-purpose ticket reduces that window to near zero and cannot be reused
/// against the Web API (different audience).
/// </summary>
public interface IConnectionTicketService
{
    /// <summary>Issue a ticket scoped to one Gateway WebSocket handshake.</summary>
    string Issue(string userId, int maxSessions);

    // Constants mirrored by the Gateway so both sides agree on the contract.
    public const string GatewayAudience = "WinGateGateway";
    public const string PurposeClaim = "purpose";
    public const string PurposeValue = "gateway-ws";
}

public sealed class ConnectionTicketService : IConnectionTicketService
{
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);
    private readonly IConfiguration _config;
    private readonly string _jwtKey;

    public ConnectionTicketService(IConfiguration config, IHostEnvironment environment)
    {
        _config = config;
        _jwtKey = JwtKeyProvider.Resolve(config["Jwt:Key"], environment.IsProduction());
    }

    public string Issue(string userId, int maxSessions)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtKey));
        var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var now = DateTime.UtcNow;

        // Use ClaimTypes.NameIdentifier so the Gateway keeps its existing
        // FindFirstValue(ClaimTypes.NameIdentifier) extraction unchanged.
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim("maxSessions", maxSessions.ToString()),
            new Claim(IConnectionTicketService.PurposeClaim, IConnectionTicketService.PurposeValue),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N"))
        };

        var token = new JwtSecurityToken(
            issuer: _config["Jwt:Issuer"] ?? "WinGate",
            audience: IConnectionTicketService.GatewayAudience,
            claims: claims,
            notBefore: now,
            expires: now.Add(Lifetime),
            signingCredentials: creds);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
