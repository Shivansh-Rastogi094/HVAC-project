using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;

namespace HvacConnect.Api.Services;

/// <summary>
/// Limits registry lists to the records the acting user may see.
/// End users see only their own company; technicians see only what their assigned tickets touch;
/// Super Admins, Vendor Admins and Service Coordinators keep the full lists.
/// </summary>
public static class DataScope
{
    public static IQueryable<CanonicalCustomer> Customers(IUnitOfWork uow, User actor) => actor.Role switch
    {
        UserRole.EndUser => uow.CanonicalCustomers.Where(c => c.Id == actor.CustomerId),
        UserRole.Technician => uow.CanonicalCustomers.Where(c =>
            uow.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.CanonicalCustomerId == c.Id)),
        _ => uow.CanonicalCustomers
    };

    public static IQueryable<BrandCustomerAccount> BrandAccounts(IUnitOfWork uow, User actor) => actor.Role switch
    {
        UserRole.EndUser => uow.BrandCustomerAccounts.Where(a => a.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => uow.BrandCustomerAccounts.Where(a => false),
        _ => uow.BrandCustomerAccounts
    };

    public static IQueryable<SiteLocation> Locations(IUnitOfWork uow, User actor) => actor.Role switch
    {
        UserRole.EndUser => uow.SiteLocations.Where(s => s.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => uow.SiteLocations.Where(s =>
            uow.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.SiteLocationId == s.Id)),
        _ => uow.SiteLocations
    };

    public static IQueryable<AssetEquipment> Assets(IUnitOfWork uow, User actor) => actor.Role switch
    {
        UserRole.EndUser => uow.AssetEquipment.Where(a => a.SiteLocation!.CanonicalCustomerId == actor.CustomerId),
        UserRole.Technician => uow.AssetEquipment.Where(a =>
            uow.ServiceTickets.Any(t => t.AssignedTechnicianId == actor.Id && t.AssetEquipmentId == a.Id)),
        _ => uow.AssetEquipment
    };
}
