using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using GovCloud.Modules.Identity.Contracts;
using Microsoft.IdentityModel.Tokens;

namespace GovCloud.Host.IntegrationTests.Authentication;

internal sealed class JwtTestKeys : IDisposable
{
    internal const string Authority = "https://auth.test.invalid/realms/govcloud";
    internal const string Audience = "govcloud-api";
    internal const string KeyId = "govcloud-test-key";

    private readonly RSA _rsa = RSA.Create(2048);
    private bool _disposed;

    public RsaSecurityKey SecurityKey { get; }

    public JwtTestKeys()
    {
        SecurityKey = new RsaSecurityKey(_rsa) { KeyId = KeyId };
    }

    public string Mint(
        string subject,
        DateTime? expires = null,
        DateTime? notBefore = null,
        string? issuer = null,
        string? audience = null,
        IEnumerable<Claim>? extraClaims = null,
        SigningCredentials? credentials = null)
    {
        var now = DateTime.UtcNow;
        var claims = new List<Claim>
        {
            new(GovCloudClaimTypes.Subject, subject),
        };

        if (extraClaims is not null)
        {
            claims.AddRange(extraClaims);
        }

        var resolvedExpires = expires ?? now.AddMinutes(5);
        var resolvedNotBefore = notBefore ?? resolvedExpires.AddMinutes(-5);
        if (resolvedNotBefore >= resolvedExpires)
        {
            resolvedNotBefore = resolvedExpires.AddMinutes(-5);
        }

        var token = new JwtSecurityToken(
            issuer: issuer ?? Authority,
            audience: audience ?? Audience,
            claims: claims,
            notBefore: resolvedNotBefore,
            expires: resolvedExpires,
            signingCredentials: credentials ?? new SigningCredentials(SecurityKey, SecurityAlgorithms.RsaSha256));

        return new JwtSecurityTokenHandler().WriteToken(token);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _rsa.Dispose();
    }
}
