using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Requests;

// ---- Authentication ----
public sealed record LoginRequest(string? Email, string? Password) : IActorRequest;
public sealed record RefreshRequest(string? RefreshToken) : IActorRequest;
public sealed record SignupRequest(string? Name, string? Email, string? Password, string? FirstName = null, string? LastName = null,
    string? CompanyName = null, string? BillingAddress = null) : IActorRequest;

// ---- Vendors & onboarding ----
public sealed record VendorCreateRequest(string? VendorCode, string? BrandName, string? Region, string? LegalEntityName,
    string? PrimaryContactName, string? PrimaryContactEmail, string? PrimaryContactPhone, int ActingUserId,
    string? AdminFirstName = null, string? AdminLastName = null, string? AdminEmail = null, string? AdminPassword = null) : IActorRequest;
public sealed record VendorUpdateRequest(VendorStatus? Status, OnboardingPhase? OnboardingPhase, DateOnly? CutoverDate) : IActorRequest;
public sealed record VendorAdminCreateRequest(int ActingUserId, string? FirstName, string? LastName, string? Email, string? Password) : IActorRequest;
public sealed record ActingUserRequest(int ActingUserId) : IActorRequest;
public sealed record ChecklistCreateRequest(int ActingUserId, string? Phase, string? TaskDescription) : IActorRequest;
public sealed record OnboardingUpdateRequest(bool? IsCompleted, int? CompletedByUserId, string? TaskDescription = null,
    DateOnly? CutoverDate = null, int? ActingUserId = null) : IActorRequest;

// ---- Customers, locations, assets ----
public sealed record CustomerCreateRequest(string CanonicalCode, string CustomerName, CustomerType CustomerType, string? PrimaryContactName,
    string? PrimaryContactEmail, string? PrimaryContactPhone, string? BillingAddress) : IActorRequest;
public sealed record LocationCreateRequest(string? SiteCode, int CanonicalCustomerId, int? PrimaryVendorId, string SiteName, string AddressLine,
    string City, string State, string PostalCode, string? SiteContactName, string? SiteContactPhone, string? AccessInstructions,
    string? TimeZone, string? OperatingHours, int ActingUserId) : IActorRequest;
public sealed record AssetCreateRequest(int SiteLocationId, AssetCategory Category, string Manufacturer, string? ModelNumber,
    string? SerialNumber, string? RefrigerantType, DateOnly? InstallDate, DateOnly? WarrantyEndDate, AssetStatus? Status,
    int? SourceVendorId, int ActingUserId) : IActorRequest;

// ---- Tickets ----
public sealed record TicketCreateRequest(string TicketNumber, int CanonicalCustomerId, int SiteLocationId, int AssetEquipmentId, int? VendorId,
    string Title, string? Description, TicketPriority Priority, int? RaisedByUserId, int ActingUserId) : IActorRequest;
public sealed record TicketUpdateRequest(int ActingUserId, TicketStatus? Status, TicketPriority? Priority, SLAState? SLAState,
    int? AssignedTechnicianId, string? ResolutionNotes, bool ResolutionReviewed = false, string? AdminOverrideReason = null) : IActorRequest;
public sealed record TicketClaimRequest(int CoordinatorId) : IActorRequest;
public sealed record TicketTakeoverRequest(int CoordinatorId, string? Reason) : IActorRequest;
public sealed record TicketAssignRequest(int ActingUserId, int TechnicianId) : IActorRequest;
public sealed record TicketStatusRequest(int ActingUserId, TicketStatus Status, string? ResolutionNotes,
    bool ResolutionReviewed = false, string? AdminOverrideReason = null) : IActorRequest;
public sealed record CommentCreateRequest(int AuthorUserId, string CommentText, bool IsInternalOnly,
    CommentType? CommentType = null) : IActorRequest;

/// <summary>Query-string filters for GET /api/tickets.</summary>
public sealed record TicketQuery(int? OwnerCoordinatorId, int? AssignedTechnicianId, int? VendorId, bool? UnclaimedOnly, bool? MyClaimed, TicketStatus? Status);

// ---- Staff ----
public sealed record TechnicianCreateRequest(string? FirstName, string? LastName, string? Email, string? Password, string? PhoneNumber,
    int VendorId, string? Specialisation, int ActingUserId, string? EmployeeCode = null) : IActorRequest;
public sealed record TechnicianAvailabilityRequest(int ActingUserId, TechnicianAvailability? Availability) : IActorRequest;
public sealed record CoordinatorCreateRequest(string? FirstName, string? LastName, string? Email, string? Password, string? PhoneNumber,
    int VendorId, int ActingUserId) : IActorRequest;

// ---- Imports & duplicates ----
/// <summary>Multipart form for POST /api/imports. Numeric fields are kept as text so bad values get a friendly 400.</summary>
public sealed record ImportUploadRequest(IFormFile? File, string? VendorId, string? UploadedByUserId, string? EntityType, string? BatchDescription) : IActorRequest;
public sealed record ImportUpdateRequest(ImportJobStatus? Status, string? MappingConfigJson, string? BatchDescription) : IActorRequest;
public sealed record DuplicateDecisionRequest(DuplicateDecision Decision, string? Notes, int? UserId, int? ActingUserId = null, string? Action = null) : IActorRequest;
