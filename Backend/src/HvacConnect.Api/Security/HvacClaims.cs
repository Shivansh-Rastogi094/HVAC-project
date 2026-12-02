using System.Security.Claims;
using Microsoft.IdentityModel.JsonWebTokens;

namespace HvacConnect.Api.Security;

/// <summary>Custom claim names carried in access tokens alongside the registered "sub", "email" and "role".</summary>
public static class HvacClaims
{
    public const string Role = "role";
    public const string VendorId = "vendor_id";
    public const string CustomerId = "customer_id";

    /// <summary>The signed-in user's id (the token subject), or null when unauthenticated.</summary>
    public static int? UserId(ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(JwtRegisteredClaimNames.Sub), out var id) ? id : null;
}
