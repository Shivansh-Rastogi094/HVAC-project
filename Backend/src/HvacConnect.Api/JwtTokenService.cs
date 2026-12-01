using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

/// <summary>Settings bound from the "Jwt" configuration section.</summary>
internal sealed class JwtOptions
{
    public string Issuer { get; set; } = "HvacConnect.Api";
    public string Audience { get; set; } = "HvacConnect.Frontend";
    /// <summary>HMAC-SHA256 key, at least 32 bytes. Supply via the Jwt__SigningKey environment variable or user secrets.</summary>
    public string? SigningKey { get; set; }
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}

/// <summary>Custom claim names carried in access tokens alongside the registered "sub", "email" and "role".</summary>
internal static class HvacClaims
{
    public const string Role = "role";
    public const string VendorId = "vendor_id";
    public const string CustomerId = "customer_id";

    public static int? UserId(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}

internal sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

/// <summary>
/// Issues short-lived access tokens (JWT) and long-lived, rotating, server-tracked refresh tokens.
/// Refresh tokens are opaque random values; only their SHA-256 hash is stored.
/// </summary>
internal sealed class JwtTokenService
{
    // A refresh token presented again within this window after rotation is treated as a benign race
    // (e.g. two browser tabs refreshing at once) rather than token theft.
    private static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

    private readonly JwtOptions _options;
    private readonly JsonWebTokenHandler _handler = new();

    public JwtTokenService(JwtOptions options, SymmetricSecurityKey signingKey)
    {
        _options = options;
        SigningKey = signingKey;
    }

    public SymmetricSecurityKey SigningKey { get; }

    public TokenValidationParameters ValidationParameters => new()
    {
        ValidateIssuer = true, ValidIssuer = _options.Issuer,
        ValidateAudience = true, ValidAudience = _options.Audience,
        ValidateIssuerSigningKey = true, IssuerSigningKey = SigningKey,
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

    public (string Token, DateTime ExpiresAt) CreateAccessToken(User user)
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
            SigningCredentials = new SigningCredentials(SigningKey, SecurityAlgorithms.HmacSha256)
        });
        return (token, expires);
    }

    /// <summary>Creates a refresh token for the user and stages it on the context; the caller saves changes.</summary>
    public IssuedRefreshToken AddRefreshToken(HvacDbContext db, int userId)
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var expires = DateTime.UtcNow.AddDays(_options.RefreshTokenDays);
        db.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = Hash(token), ExpiresAt = expires });
        return new IssuedRefreshToken(token, expires);
    }

    /// <summary>
    /// Exchanges a refresh token for a new one. Returns null when the token is unknown, expired, revoked, or the
    /// user is inactive. Replaying an already-rotated token outside the grace window revokes all of the user's sessions.
    /// </summary>
    public async Task<(User User, IssuedRefreshToken Refresh)?> RotateRefreshTokenAsync(HvacDbContext db, string? presented)
    {
        if (string.IsNullOrWhiteSpace(presented)) return null;
        var hash = Hash(presented);
        var stored = await db.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null) return null;
        var now = DateTime.UtcNow;
        if (stored.RevokedAt.HasValue)
        {
            var rotatedRecently = stored.ReplacedByTokenHash is not null && now - stored.RevokedAt.Value < ReuseGracePeriod;
            if (!rotatedRecently) await RevokeAllAsync(db, stored.UserId);
            return null;
        }
        if (stored.ExpiresAt <= now) return null;
        var user = await db.Users.Include(u => u.Vendor).Include(u => u.Customer).FirstOrDefaultAsync(u => u.Id == stored.UserId && u.IsActive);
        if (user is null) return null;

        var next = AddRefreshToken(db, user.Id);
        var nextHash = Hash(next.Token);
        await using var tx = await db.Database.BeginTransactionAsync();
        // Conditional update so two concurrent requests cannot both rotate the same token.
        var claimed = await db.RefreshTokens.Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.ReplacedByTokenHash, nextHash));
        if (claimed == 0) return null;
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return (user, next);
    }

    public async Task RevokeAsync(HvacDbContext db, string? presented)
    {
        if (string.IsNullOrWhiteSpace(presented)) return;
        var hash = Hash(presented);
        await db.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
    }

    public static Task RevokeAllAsync(HvacDbContext db, int userId) =>
        db.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
