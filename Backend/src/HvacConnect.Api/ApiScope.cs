using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

/// <summary>
/// Limits list endpoints to the records the acting user may see.
/// End users see only their own company; technicians see only what their assigned tickets touch;
/// Super Admins, Vendor Admins and Service Coordinators keep the full lists.
/// </summary>
internal static class ApiScope
{
    public static Task<User?> ActorAsync(HvacDbContext db, int actingUserId) =>
        db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);

    public static IQueryable<CanonicalCustomer> Customers(HvacDbContext db, User actor) => actor.Role switch
    {
        UserRole.EndUser => db.CanonicalCustomers.Where(c => c.Id == actor.CustomerId),
        UserRole.Technician => db.CanonicalCustomers.Where(c =>
            db.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.CanonicalCustomerId == c.Id)),
        _ => db.CanonicalCustomers
    };

    public static IQueryable<BrandCustomerAccount> BrandAccounts(HvacDbContext db, User actor) => actor.Role switch
    {
        UserRole.EndUser => db.BrandCustomerAccounts.Where(a => a.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => db.BrandCustomerAccounts.Where(a => false),
        _ => db.BrandCustomerAccounts
    };

    public static IQueryable<SiteLocation> Locations(HvacDbContext db, User actor) => actor.Role switch
    {
        UserRole.EndUser => db.SiteLocations.Where(s => s.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => db.SiteLocations.Where(s =>
            db.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.SiteLocationId == s.Id)),
        _ => db.SiteLocations
    };

    public static IQueryable<AssetEquipment> Assets(HvacDbContext db, User actor) => actor.Role switch
    {
        UserRole.EndUser => db.AssetEquipment.Where(a => a.SiteLocation!.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => db.AssetEquipment.Where(a =>
            db.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.AssetEquipmentId == a.Id)),
        _ => db.AssetEquipment
    };
}
