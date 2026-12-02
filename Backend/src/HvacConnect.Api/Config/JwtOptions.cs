namespace HvacConnect.Api.Config;

/// <summary>Settings bound from the "Jwt" configuration section.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = "HvacConnect.Api";
    public string Audience { get; set; } = "HvacConnect.Frontend";
    /// <summary>HMAC-SHA256 key, at least 32 bytes. Supply via the Jwt__SigningKey environment variable or user secrets.</summary>
    public string? SigningKey { get; set; }
    public int AccessTokenMinutes { get; set; } = 15;
    public int RefreshTokenDays { get; set; } = 7;
}
