using System.Security.Claims;
using HvacConnect.Core.Domain.Enums;
using Microsoft.AspNetCore.Authorization;

/// <summary>
/// Named authorization policies built on the access token's "role" claim, plus helpers for vendor scoping.
/// Endpoints that already resolve the actor and check its role inline keep those checks; these policies cover
/// the endpoints that previously had no role check at all.
/// </summary>
internal static class RolePolicies
{
    /// <summary>Platform administration: vendor lifecycle, audit, global dashboard.</summary>
    public const string SuperAdmin = nameof(SuperAdmin);
    /// <summary>Data onboarding (imports, duplicate review, onboarding checklist): Super Admins, and Vendor Admins for their own vendor.</summary>
    public const string DataOnboarding = nameof(DataOnboarding);
    /// <summary>Staff account management (creating Service Coordinators): Super Admins, and Vendor Admins for their own vendor.</summary>
    public const string StaffManagement = nameof(StaffManagement);

    public static void Register(AuthorizationOptions options)
    {
        options.AddPolicy(SuperAdmin, p => p.RequireAuthenticatedUser().RequireRole(nameof(UserRole.SuperAdmin)));
        options.AddPolicy(DataOnboarding, p => p.RequireAuthenticatedUser()
            .RequireRole(nameof(UserRole.SuperAdmin), nameof(UserRole.VendorAdmin)));
        options.AddPolicy(StaffManagement, p => p.RequireAuthenticatedUser()
            .RequireRole(nameof(UserRole.SuperAdmin), nameof(UserRole.VendorAdmin)));
    }

    public static bool IsSuperAdmin(ClaimsPrincipal user) => user.IsInRole(nameof(UserRole.SuperAdmin));

    public static bool IsStaff(ClaimsPrincipal user) =>
        user.IsInRole(nameof(UserRole.SuperAdmin)) || user.IsInRole(nameof(UserRole.VendorAdmin)) || user.IsInRole(nameof(UserRole.ServiceCoordinator));

    public static int? VendorId(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(HvacClaims.VendorId), out var id) ? id : null;

    /// <summary>
    /// Vendor filter for data-onboarding reads: null means unrestricted (Super Admin); otherwise the caller's own vendor
    /// (-1 when a non-admin somehow has no vendor, which matches nothing).
    /// </summary>
    public static int? VendorFilter(ClaimsPrincipal user) => IsSuperAdmin(user) ? null : VendorId(user) ?? -1;

    /// <summary>True when the caller may act on records belonging to <paramref name="vendorId"/>.</summary>
    public static bool CanAccessVendor(ClaimsPrincipal user, int? vendorId) =>
        IsSuperAdmin(user) || vendorId.HasValue && VendorId(user) == vendorId;
}
