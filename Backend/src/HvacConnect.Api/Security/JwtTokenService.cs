using System.Security.Cryptography;
using System.Text;
using HvacConnect.Api.Config;
using HvacConnect.Core.Domain.Entities;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HvacConnect.Api.Security;

/// <summary>Issues and describes how to validate short-lived JWT access tokens.</summary>
public interface IJwtTokenService
{
    TokenValidationParameters ValidationParameters { get; }
    AccessToken CreateAccessToken(User user);
}

public sealed record AccessToken(string Token, DateTime ExpiresAt);

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly SymmetricSecurityKey _signingKey;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(JwtOptions options, SymmetricSecurityKey signingKey)
    {
        _options = options;
        _signingKey = signingKey;
    }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true, ValidIssuer = _options.Issuer,
        ValidateAudience = true, ValidAudience = _options.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = _signingKey,
        ValidateLifetime = true, ClockSkew = TimeSpan.FromSeconds(30),
        NameClaimType = JwtRegisteredClaimNames.Sub, RoleClaimType = HvacClaims.Role
    };

    /// <summary>Resolves the signing key from configuration, or generates an ephemeral one when none is configured.</summary>
    public static SymmetricSecurityKey ResolveSigningKey(JwtOptions options, ILogger logger)
    {
        if (!string.IsNullOrWhiteSpace(options.SigningKey))
        {
            var bytes = Encoding.UTF8.GetBytes(options.SigningKey);
            if (bytes.Length < 32) throw new InvalidOperationException("Jwt:SigningKey must be at least 32 bytes.");
            return new SymmetricSecurityKey(bytes);
        }
        logger.LogWarning("Jwt:SigningKey is not configured; using an ephemeral key. Access tokens will stop validating when the API restarts " +
            "(clients recover via the refresh endpoint). Set Jwt__SigningKey for stable or multi-instance deployments.");
        return new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(64));
    }

    public AccessToken CreateAccessToken(User user)
    {
        var now = DateTime.UtcNow;
        var expires = now.AddMinutes(_options.AccessTokenMinutes);
        var claims = new Dictionary<string, object>
        {
            [JwtRegisteredClaimNames.Sub] = user.Id.ToString(),
            [JwtRegisteredClaimNames.Email] = user.Email,
            [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            [HvacClaims.Role] = user.Role.ToString()
        };
        if (user.VendorId.HasValue) claims[HvacClaims.VendorId] = user.VendorId.Value.ToString();
        if (user.CustomerId.HasValue) claims[HvacClaims.CustomerId] = user.CustomerId.Value.ToString();
        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = _options.Issuer, Audience = _options.Audience, Claims = claims,
            IssuedAt = now, NotBefore = now, Expires = expires,
            SigningCredentials = new SigningCredentials(_signingKey, SecurityAlgorithms.HmacSha256)
        });
        return new AccessToken(token, expires);
    }
}
