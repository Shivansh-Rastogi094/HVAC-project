using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Responses;

public sealed record CustomerListItemResponse
{
    public int Id { get; init; }
    public string CanonicalCode { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public CustomerType CustomerType { get; init; }
    public string? PrimaryContactName { get; init; }
    public string? PrimaryContactEmail { get; init; }
    public string? PrimaryContactPhone { get; init; }
    public string? BillingAddress { get; init; }
    public CustomerStatus Status { get; init; }
}

/// <summary>Full customer record (scalar fields), returned when a customer is created.</summary>
public sealed record CustomerResponse
{
    public int Id { get; init; }
    public string CanonicalCode { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public string NormalizedName { get; init; } = "";
    public CustomerType CustomerType { get; init; }
    public string? PrimaryContactName { get; init; }
    public string? PrimaryContactEmail { get; init; }
    public string? PrimaryContactPhone { get; init; }
    public string? BillingAddress { get; init; }
    public CustomerStatus Status { get; init; }
    public bool IsSelfRegistered { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed record BrandAccountResponse
{
    public int Id { get; init; }
    public int CanonicalCustomerId { get; init; }
    public string CanonicalCode { get; init; } = "";
    public int VendorId { get; init; }
    public string VendorCode { get; init; } = "";
    public string VendorName { get; init; } = "";
    public string LocalAccountNumber { get; init; } = "";
    public string? AccountStatus { get; init; }
}

public sealed record LocationListItemResponse
{
    public int Id { get; init; }
    public string SiteCode { get; init; } = "";
    public string SiteName { get; init; } = "";
    public string SiteType { get; init; } = "";
    public int CanonicalCustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public int? PrimaryVendorId { get; init; }
    public string? VendorName { get; init; }
    public string AddressLine { get; init; } = "";
    public string City { get; init; } = "";
    public string State { get; init; } = "";
    public string PostalCode { get; init; } = "";
    public string TimeZone { get; init; } = "";
    public string? OperatingHours { get; init; }
    public string? AccessInstructions { get; init; }
    public bool IsActive { get; init; }
}

/// <summary>Full site record (scalar fields), returned when a location is created.</summary>
public sealed record LocationResponse
{
    public int Id { get; init; }
    public string SiteCode { get; init; } = "";
    public int CanonicalCustomerId { get; init; }
    public int? PrimaryVendorId { get; init; }
    public int? ParentSiteId { get; init; }
    public string SiteName { get; init; } = "";
    public string SiteType { get; init; } = "";
    public string AddressLine { get; init; } = "";
    public string City { get; init; } = "";
    public string State { get; init; } = "";
    public string PostalCode { get; init; } = "";
    public string TimeZone { get; init; } = "";
    public string? OperatingHours { get; init; }
    public string? AccessInstructions { get; init; }
    public string? SiteContactName { get; init; }
    public string? SiteContactPhone { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record AssetListItemResponse
{
    public int Id { get; init; }
    public string AssetTag { get; init; } = "";
    public AssetCategory Category { get; init; }
    public string Manufacturer { get; init; } = "";
    public string? ModelNumber { get; init; }
    public string? SerialNumber { get; init; }
    public string? RefrigerantType { get; init; }
    public AssetStatus Status { get; init; }
    public int SiteLocationId { get; init; }
    public string LocationName { get; init; } = "";
    public string CustomerName { get; init; } = "";
    public DateOnly? InstallDate { get; init; }
    public DateOnly? WarrantyEndDate { get; init; }
    public string WarrantyState { get; init; } = "Unknown";
}

public sealed record AssetCreatedResponse
{
    public int Id { get; init; }
    public string AssetTag { get; init; } = "";
    public AssetCategory Category { get; init; }
    public string Manufacturer { get; init; } = "";
    public string? ModelNumber { get; init; }
    public string? SerialNumber { get; init; }
    public string? RefrigerantType { get; init; }
    public AssetStatus Status { get; init; }
    public int SiteLocationId { get; init; }
    public string LocationName { get; init; } = "";
    public DateOnly? InstallDate { get; init; }
    public DateOnly? WarrantyEndDate { get; init; }
    public string WarrantyState { get; init; } = "Unknown";
    public int? SourceVendorId { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>Group-wide counters for the Super Admin dashboard.</summary>
public sealed record DashboardSummaryResponse(int Vendors, int Customers, int Locations, int Assets, int OpenTickets, int SlaBreaches, int PendingDuplicates);

public sealed record AuditEntryResponse
{
    public long Id { get; init; }
    public int SiteLocationId { get; init; }
    public string ChangeType { get; init; } = "";
    public string? ReasonNotes { get; init; }
    public DateTime EffectiveDate { get; init; }
    public int? ChangedByUserId { get; init; }
}
