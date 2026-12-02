using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Responses;

public sealed record TechnicianListItemResponse
{
    public int Id { get; init; }
    public string? EmployeeCode { get; init; }
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? PhoneNumber { get; init; }
    public string? Specialisation { get; init; }
    public TechnicianAvailability AvailabilityStatus { get; init; }
    public int? VendorId { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public bool IsActive { get; init; }
}

public sealed record CoordinatorListItemResponse
{
    public int Id { get; init; }
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? PhoneNumber { get; init; }
    public int? VendorId { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>A newly created staff account (technician, coordinator or vendor admin).</summary>
public sealed record StaffResponse
{
    public int Id { get; init; }
    public string? EmployeeCode { get; init; }
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? PhoneNumber { get; init; }
    public string? Specialisation { get; init; }
    public string Role { get; init; } = "";
    public int? VendorId { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>A technician ranked for a ticket: specialisation match first, then lightest workload.</summary>
public sealed record TechnicianSuggestionResponse
{
    public int Id { get; init; }
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? PhoneNumber { get; init; }
    public int? VendorId { get; init; }
    public string? VendorName { get; init; }
    public string? Specialisation { get; init; }
    public bool IsSpecialisationMatch { get; init; }
    public int ActiveJobs { get; init; }
    public string Availability { get; init; } = "";
}

public sealed record TechnicianScheduleResponse(TechnicianProfileResponse Technician, int ActiveJobs, IReadOnlyList<ScheduledJobResponse> Jobs);

public sealed record TechnicianAvailabilityResponse(int TechnicianId, TechnicianAvailability Availability);

public sealed record TechnicianProfileResponse
{
    public int Id { get; init; }
    public string? EmployeeCode { get; init; }
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Email { get; init; } = "";
    public string? PhoneNumber { get; init; }
    public int? VendorId { get; init; }
    public string? VendorName { get; init; }
    public string? Specialisation { get; init; }
    public string Availability { get; init; } = "";
    public bool IsActive { get; init; }
}

public sealed record ScheduledJobResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public TicketStatus Status { get; init; }
    public TicketPriority Priority { get; init; }
    public DateTime? TargetResponseAt { get; init; }
    public DateTime? TargetResolutionAt { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public string CustomerName { get; init; } = "";
    public string LocationName { get; init; } = "";
    public string AssetTag { get; init; } = "";
    public SLAState SlaState { get; init; }
}
