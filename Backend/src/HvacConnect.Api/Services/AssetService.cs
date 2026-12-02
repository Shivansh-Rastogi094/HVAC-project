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

/// <summary>HVAC / refrigeration equipment registry.</summary>
public sealed class AssetService(IUnitOfWork uow) : IAssetService
{
    public async Task<ServiceResult<IReadOnlyList<AssetListItemResponse>>> ListAsync(int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var assets = await DataScope.Assets(uow, actor).Include(x => x.SiteLocation).ThenInclude(x => x!.Customer).Select(x => new AssetListItemResponse
        {
            Id = x.Id, AssetTag = x.AssetTag, Category = x.Category, Manufacturer = x.Manufacturer, ModelNumber = x.ModelNumber,
            SerialNumber = x.SerialNumber, RefrigerantType = x.RefrigerantType, Status = x.Status, SiteLocationId = x.SiteLocationId,
            LocationName = x.SiteLocation!.SiteName, CustomerName = x.SiteLocation.Customer!.CustomerName,
            InstallDate = x.InstallDate, WarrantyEndDate = x.WarrantyEndDate
        }).ToListAsync();
        var today = DateOnly.FromDateTime(DateTime.UtcNow);
        return ServiceResult<IReadOnlyList<AssetListItemResponse>>.Ok(assets.Select(asset => asset with
        {
            WarrantyState = asset.WarrantyEndDate is null ? "Unknown" : asset.WarrantyEndDate < today ? "Expired" : "Active"
        }).ToList());
    }

    public async Task<ServiceResult<AssetCreatedResponse>> CreateAsync(AssetCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var site = await uow.SiteLocations.FirstOrDefaultAsync(s => s.Id == x.SiteLocationId && s.IsActive);
        if (site is null || actor.Role == UserRole.EndUser && actor.CustomerId != site.CanonicalCustomerId ||
            actor.Role is UserRole.VendorAdmin or UserRole.ServiceCoordinator && actor.VendorId.HasValue && site.PrimaryVendorId != actor.VendorId)
            return ServiceError.Forbidden();
        if (!Enum.IsDefined(typeof(AssetCategory), x.Category))
            return ServiceError.Validation("category", "Select a valid category.");
        var manufacturer = InputValidator.ValidateRequiredText(x.Manufacturer, "Manufacturer", 2, 100);
        if (!manufacturer.isValid) return ServiceError.Validation("manufacturer", manufacturer.errorMessage);
        if (!InputValidator.ValidateOptionalText(x.ModelNumber, "Model number", 100).isValid ||
            !InputValidator.ValidateOptionalText(x.SerialNumber, "Serial number", 100).isValid ||
            !InputValidator.ValidateOptionalText(x.RefrigerantType, "Refrigerant type", 30).isValid)
            return ServiceError.Validation("equipment", "Model, serial, or refrigerant field exceeds the allowed length.");
        var serialNumber = string.IsNullOrWhiteSpace(x.SerialNumber) ? null : x.SerialNumber.Trim();
        if (serialNumber is not null && await uow.AssetEquipment.AnyAsync(a =>
                a.SerialNumber != null && a.SerialNumber.ToLower() == serialNumber.ToLower()))
            return ServiceError.Conflict("A unit with this serial number is already registered.");

        var asset = new AssetEquipment
        {
            AssetTag = $"TMP-{Guid.NewGuid():N}"[..30], SiteLocationId = x.SiteLocationId, Category = x.Category, Manufacturer = x.Manufacturer.Trim(),
            ModelNumber = x.ModelNumber, SerialNumber = serialNumber, RefrigerantType = x.RefrigerantType,
            InstallDate = x.InstallDate, WarrantyEndDate = x.WarrantyEndDate,
            SourceVendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId : null, Status = x.Status ?? AssetStatus.Active
        };
        await using var transaction = await uow.BeginTransactionAsync();
        uow.AssetEquipment.Add(asset);
        await uow.SaveChangesAsync();
        var prefix = x.Category switch
        {
            AssetCategory.RooftopUnit => "RTU",
            AssetCategory.Chiller => "CH",
            AssetCategory.Boiler => "BLR",
            AssetCategory.WalkInCoolerFreezer => "WIK",
            AssetCategory.RefrigerationRack => "RCK",
            _ => "AST"
        };
        var assetTag = $"{prefix}-{asset.Id:D5}";
        while (await uow.AssetEquipment.AnyAsync(a => a.Id != asset.Id && a.AssetTag.ToLower() == assetTag.ToLower()))
            assetTag = $"{prefix}-{Guid.NewGuid():N}"[..30];
        asset.AssetTag = assetTag;
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult<AssetCreatedResponse>.Created($"/api/assets/{asset.Id}", new AssetCreatedResponse
        {
            Id = asset.Id, AssetTag = asset.AssetTag, Category = asset.Category, Manufacturer = asset.Manufacturer, ModelNumber = asset.ModelNumber,
            SerialNumber = asset.SerialNumber, RefrigerantType = asset.RefrigerantType, Status = asset.Status, SiteLocationId = asset.SiteLocationId,
            LocationName = site.SiteName, InstallDate = asset.InstallDate, WarrantyEndDate = asset.WarrantyEndDate,
            WarrantyState = asset.WarrantyEndDate is null ? "Unknown" : asset.WarrantyEndDate < DateOnly.FromDateTime(DateTime.UtcNow) ? "Expired" : "Active",
            SourceVendorId = asset.SourceVendorId, CreatedAt = asset.CreatedAt
        });
    }
}
