using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Customer sites / facility locations.</summary>
public sealed class LocationService(IUnitOfWork uow) : ILocationService
{
    public async Task<ServiceResult<IReadOnlyList<LocationListItemResponse>>> ListAsync(int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var sites = await DataScope.Locations(uow, actor).Include(x => x.Customer).Include(x => x.PrimaryVendor).Select(x => new LocationListItemResponse
        {
            Id = x.Id, SiteCode = x.SiteCode, SiteName = x.SiteName, SiteType = x.SiteType, CanonicalCustomerId = x.CanonicalCustomerId,
            CustomerName = x.Customer!.CustomerName, PrimaryVendorId = x.PrimaryVendorId,
            VendorName = x.PrimaryVendor == null ? null : x.PrimaryVendor.BrandName, AddressLine = x.AddressLine, City = x.City,
            State = x.State, PostalCode = x.PostalCode, TimeZone = x.TimeZone, OperatingHours = x.OperatingHours,
            AccessInstructions = x.AccessInstructions, IsActive = x.IsActive
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<LocationListItemResponse>>.Ok(sites);
    }

    public async Task<ServiceResult<LocationResponse>> CreateAsync(LocationCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        // End users always add sites to their own company.
        var customerId = actor.Role == UserRole.EndUser ? actor.CustomerId : x.CanonicalCustomerId;
        if (!customerId.HasValue || !await uow.CanonicalCustomers.AnyAsync(c => c.Id == customerId)) return ServiceError.BadRequest("Select an existing customer.");
        if (actor.Role == UserRole.VendorAdmin && !await uow.BrandCustomerAccounts.AnyAsync(a => a.CanonicalCustomerId == customerId && a.VendorId == actor.VendorId))
            return ServiceError.Forbidden();
        if (actor.Role == UserRole.ServiceCoordinator && actor.VendorId.HasValue &&
            !await uow.BrandCustomerAccounts.AnyAsync(a => a.CanonicalCustomerId == customerId && a.VendorId == actor.VendorId))
            return ServiceError.Forbidden();

        var required = new[] { (x.SiteName, "Site name", 2, 100), (x.AddressLine, "Address", 5, 200), (x.City, "City", 2, 75), (x.State, "State", 3, 60) };
        foreach (var (value, label, min, max) in required)
        {
            var check = InputValidator.ValidateRequiredText(value, label, min, max);
            if (!check.isValid) return ServiceError.Validation(label, check.errorMessage);
        }
        var postal = InputValidator.ValidateIndianPinCode(x.PostalCode?.Trim());
        if (!postal.isValid) return ServiceError.Validation("postalCode", postal.errorMessage);
        var contact = InputValidator.ValidateRequiredText(x.SiteContactName, "Site contact name", 2, 100);
        if (!contact.isValid || !InputValidator.ValidatePhone(x.SiteContactPhone).isValid)
            return ServiceError.Validation("siteContact", "A site contact name and valid phone number are required.");

        var code = $"LOC-{Random.Shared.Next(10000, 100000)}";
        while (await uow.SiteLocations.AnyAsync(s => s.SiteCode == code)) code = $"LOC-{Random.Shared.Next(10000, 100000)}";
        var site = new SiteLocation
        {
            SiteCode = code, CanonicalCustomerId = customerId.Value, PrimaryVendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId : null,
            SiteName = x.SiteName.Trim(), AddressLine = x.AddressLine.Trim(), City = x.City.Trim(), State = x.State.Trim(), PostalCode = x.PostalCode.Trim(),
            TimeZone = x.TimeZone ?? "America/New_York", OperatingHours = x.OperatingHours, SiteContactName = x.SiteContactName,
            SiteContactPhone = x.SiteContactPhone, AccessInstructions = x.AccessInstructions
        };
        uow.SiteLocations.Add(site);
        await uow.SaveChangesAsync();
        return ServiceResult<LocationResponse>.Created($"/api/locations/{site.Id}", site.ToLocationResponse());
    }
}
