using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Core.Domain.Entities;

namespace HvacConnect.Api.Mapping;

/// <summary>Entity → response DTO conversions shared by several services.</summary>
public static class DtoMapper
{
    public static UserResponse ToUserResponse(this User u) => new()
    {
        Id = u.Id, Email = u.Email, Name = $"{u.FirstName} {u.LastName}", FirstName = u.FirstName, LastName = u.LastName,
        Role = u.Role.ToString(), VendorId = u.VendorId, VendorCode = u.Vendor?.VendorCode, VendorName = u.Vendor?.BrandName,
        CustomerId = u.CustomerId, CustomerName = u.Customer?.CustomerName, EmployeeCode = u.EmployeeCode, Specialisation = u.Specialisation
    };

    public static SessionResponse ToSessionResponse(this User u, AccessToken access, IssuedRefreshToken refresh) => new()
    {
        User = u.ToUserResponse(), AccessToken = access.Token, AccessTokenExpiresAt = access.ExpiresAt,
        RefreshToken = refresh.Token, RefreshTokenExpiresAt = refresh.ExpiresAt
    };

    public static StaffResponse ToStaffResponse(this User u, string? vendorName = null, string? vendorCode = null) => new()
    {
        Id = u.Id, EmployeeCode = u.EmployeeCode, FirstName = u.FirstName, LastName = u.LastName, Email = u.Email,
        PhoneNumber = u.PhoneNumber, Specialisation = u.Specialisation, Role = u.Role.ToString(), VendorId = u.VendorId,
        VendorCode = u.Vendor?.VendorCode ?? vendorCode, VendorName = u.Vendor?.BrandName ?? vendorName, IsActive = u.IsActive, CreatedAt = u.CreatedAt
    };

    public static VendorResponse ToVendorResponse(this Vendor v) => new()
    {
        Id = v.Id, VendorCode = v.VendorCode, BrandName = v.BrandName, LegalEntityName = v.LegalEntityName, Region = v.Region,
        PrimaryContactName = v.PrimaryContactName, PrimaryContactEmail = v.PrimaryContactEmail, PrimaryContactPhone = v.PrimaryContactPhone,
        Status = v.Status, OnboardingPhase = v.OnboardingPhase, Phase1ApprovedAt = v.Phase1ApprovedAt, Phase1ApprovedByUserId = v.Phase1ApprovedByUserId,
        CutoverDate = v.CutoverDate, IsActive = v.IsActive, CreatedAt = v.CreatedAt, CompletedAt = v.CompletedAt, CompletedByUserId = v.CompletedByUserId
    };

    public static OnboardingItemResponse ToOnboardingItemResponse(this VendorOnboardingChecklist c) => new()
    {
        Id = c.Id, VendorId = c.VendorId, TaskCode = c.TaskCode, Phase = c.Phase, TaskDescription = c.TaskDescription,
        SortOrder = c.SortOrder, IsCompleted = c.IsCompleted, CompletedByUserId = c.CompletedByUserId, CompletedAt = c.CompletedAt
    };

    public static CustomerResponse ToCustomerResponse(this CanonicalCustomer c) => new()
    {
        Id = c.Id, CanonicalCode = c.CanonicalCode, CustomerName = c.CustomerName, NormalizedName = c.NormalizedName,
        CustomerType = c.CustomerType, PrimaryContactName = c.PrimaryContactName, PrimaryContactEmail = c.PrimaryContactEmail,
        PrimaryContactPhone = c.PrimaryContactPhone, BillingAddress = c.BillingAddress, Status = c.Status,
        IsSelfRegistered = c.IsSelfRegistered, CreatedAt = c.CreatedAt, UpdatedAt = c.UpdatedAt
    };

    public static LocationResponse ToLocationResponse(this SiteLocation s) => new()
    {
        Id = s.Id, SiteCode = s.SiteCode, CanonicalCustomerId = s.CanonicalCustomerId, PrimaryVendorId = s.PrimaryVendorId,
        ParentSiteId = s.ParentSiteId, SiteName = s.SiteName, SiteType = s.SiteType, AddressLine = s.AddressLine, City = s.City,
        State = s.State, PostalCode = s.PostalCode, TimeZone = s.TimeZone, OperatingHours = s.OperatingHours,
        AccessInstructions = s.AccessInstructions, SiteContactName = s.SiteContactName, SiteContactPhone = s.SiteContactPhone,
        IsActive = s.IsActive, CreatedAt = s.CreatedAt
    };

    public static TicketResponse ToTicketResponse(this ServiceTicket t) => new()
    {
        Id = t.Id, TicketNumber = t.TicketNumber, CanonicalCustomerId = t.CanonicalCustomerId, SiteLocationId = t.SiteLocationId,
        VendorId = t.VendorId, AssetEquipmentId = t.AssetEquipmentId, Title = t.Title, Description = t.Description, Priority = t.Priority,
        Status = t.Status, RaisedByUserId = t.RaisedByUserId, OwnerCoordinatorId = t.OwnerCoordinatorId, ClaimedAt = t.ClaimedAt,
        AssignedTechnicianId = t.AssignedTechnicianId, AssignedByUserId = t.AssignedByUserId, AssignedAt = t.AssignedAt,
        ScheduledStartAt = t.ScheduledStartAt, RespondedAt = t.RespondedAt, TargetResponseAt = t.TargetResponseAt,
        TargetResolutionAt = t.TargetResolutionAt, SLAState = t.SLAState, ResolvedAt = t.ResolvedAt, ClosedAt = t.ClosedAt,
        ResolutionNotes = t.ResolutionNotes, CreatedAt = t.CreatedAt, UpdatedAt = t.UpdatedAt
    };
}
