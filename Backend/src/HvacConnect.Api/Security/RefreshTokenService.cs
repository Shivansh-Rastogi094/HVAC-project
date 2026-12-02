using System.Security.Cryptography;
using System.Text;
using HvacConnect.Api.Config;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace HvacConnect.Api.Security;

public sealed record IssuedRefreshToken(string Token, DateTime ExpiresAt);

/// <summary>
/// Long-lived, rotating, server-tracked refresh tokens. Tokens are opaque random values; only their SHA-256 hash is stored.
/// </summary>
public interface IRefreshTokenService
{
    /// <summary>Creates a refresh token for the user and stages it; the caller saves changes.</summary>
    IssuedRefreshToken Issue(int userId);
    /// <summary>
    /// Exchanges a refresh token for a new one. Returns null when the token is unknown, expired, revoked, or the user is
    /// inactive. Replaying an already-rotated token outside the grace window revokes all of the user's sessions.
    /// </summary>
    Task<(User User, IssuedRefreshToken Refresh)?> RotateAsync(string? presented);
    Task RevokeAsync(string? presented);
    Task RevokeAllAsync(int userId);
}

public sealed class RefreshTokenService(IUnitOfWork uow, JwtOptions options) : IRefreshTokenService
{
    // A refresh token presented again within this window after rotation is treated as a benign race
    // (e.g. two browser tabs refreshing at once) rather than token theft.
    private static readonly TimeSpan ReuseGracePeriod = TimeSpan.FromSeconds(30);

    public IssuedRefreshToken Issue(int userId)
    {
        var token = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var expires = DateTime.UtcNow.AddDays(options.RefreshTokenDays);
        uow.RefreshTokens.Add(new RefreshToken { UserId = userId, TokenHash = Hash(token), ExpiresAt = expires });
        return new IssuedRefreshToken(token, expires);
    }

    public async Task<(User User, IssuedRefreshToken Refresh)?> RotateAsync(string? presented)
    {
        if (string.IsNullOrWhiteSpace(presented)) return null;
        var hash = Hash(presented);
        var stored = await uow.RefreshTokens.AsNoTracking().FirstOrDefaultAsync(t => t.TokenHash == hash);
        if (stored is null) return null;
        var now = DateTime.UtcNow;
        if (stored.RevokedAt.HasValue)
        {
            var rotatedRecently = stored.ReplacedByTokenHash is not null && now - stored.RevokedAt.Value < ReuseGracePeriod;
            if (!rotatedRecently) await RevokeAllAsync(stored.UserId);
            return null;
        }
        if (stored.ExpiresAt <= now) return null;
        var user = await uow.Users.GetActiveWithOrganisationAsync(stored.UserId);
        if (user is null) return null;

        var next = Issue(user.Id);
        var nextHash = Hash(next.Token);
        await using var tx = await uow.BeginTransactionAsync();
        // Conditional update so two concurrent requests cannot both rotate the same token.
        var claimed = await uow.RefreshTokens.Where(t => t.Id == stored.Id && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, now).SetProperty(t => t.ReplacedByTokenHash, nextHash));
        if (claimed == 0) return null;
        await uow.SaveChangesAsync();
        await tx.CommitAsync();
        return (user, next);
    }

    public async Task RevokeAsync(string? presented)
    {
        if (string.IsNullOrWhiteSpace(presented)) return;
        var hash = Hash(presented);
        await uow.RefreshTokens.Where(t => t.TokenHash == hash && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));
    }

    public Task RevokeAllAsync(int userId) =>
        uow.RefreshTokens.Where(t => t.UserId == userId && t.RevokedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.RevokedAt, DateTime.UtcNow));

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
}
