using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Responses;

public sealed record VendorListItemResponse
{
    public int Id { get; init; }
    public string VendorCode { get; init; } = "";
    public string BrandName { get; init; } = "";
    public string Region { get; init; } = "";
    public VendorStatus Status { get; init; }
    public OnboardingPhase OnboardingPhase { get; init; }
    /// <summary>Contact details are only shown to staff roles.</summary>
    public string? PrimaryContactName { get; init; }
    public string? PrimaryContactEmail { get; init; }
    public string? PrimaryContactPhone { get; init; }
    public bool IsActive { get; init; }
}

public sealed record VendorCreatedResponse
{
    public int Id { get; init; }
    public string VendorCode { get; init; } = "";
    public string BrandName { get; init; } = "";
    public string Region { get; init; } = "";
    public VendorStatus Status { get; init; }
    public OnboardingPhase OnboardingPhase { get; init; }
    public bool AdminCreated { get; init; }
}

public sealed record VendorDetailResponse
{
    public int Id { get; init; }
    public string VendorCode { get; init; } = "";
    public string BrandName { get; init; } = "";
    public string Region { get; init; } = "";
    public VendorStatus Status { get; init; }
    public OnboardingPhase OnboardingPhase { get; init; }
    public IEnumerable<ChecklistItemSummaryResponse> Checklists { get; init; } = [];
}

public sealed record ChecklistItemSummaryResponse
{
    public int Id { get; init; }
    public string? TaskCode { get; init; }
    public string Phase { get; init; } = "";
    public string TaskDescription { get; init; } = "";
    public int SortOrder { get; init; }
    public bool IsCompleted { get; init; }
    public int? CompletedByUserId { get; init; }
    public DateTime? CompletedAt { get; init; }
}

/// <summary>Full vendor record (scalar fields), returned by PATCH /vendors/{id} and onboarding completion.</summary>
public sealed record VendorResponse
{
    public int Id { get; init; }
    public string VendorCode { get; init; } = "";
    public string BrandName { get; init; } = "";
    public string? LegalEntityName { get; init; }
    public string Region { get; init; } = "";
    public string? PrimaryContactName { get; init; }
    public string? PrimaryContactEmail { get; init; }
    public string? PrimaryContactPhone { get; init; }
    public VendorStatus Status { get; init; }
    public OnboardingPhase OnboardingPhase { get; init; }
    public DateTime? Phase1ApprovedAt { get; init; }
    public int? Phase1ApprovedByUserId { get; init; }
    public DateOnly? CutoverDate { get; init; }
    public bool IsActive { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? CompletedAt { get; init; }
    public int? CompletedByUserId { get; init; }
}

public sealed record Phase1ApprovalResponse
{
    public int Id { get; init; }
    public OnboardingPhase OnboardingPhase { get; init; }
    public DateTime? Phase1ApprovedAt { get; init; }
    public int? Phase1ApprovedByUserId { get; init; }
}

/// <summary>An onboarding checklist row, as listed by GET /onboarding.</summary>
public sealed record OnboardingListItemResponse
{
    public int Id { get; init; }
    public int VendorId { get; init; }
    public string VendorCode { get; init; } = "";
    public string? TaskCode { get; init; }
    public string Phase { get; init; } = "";
    public string TaskDescription { get; init; } = "";
    public int SortOrder { get; init; }
    public bool IsCompleted { get; init; }
    public int? CompletedByUserId { get; init; }
    public DateTime? CompletedAt { get; init; }
}

/// <summary>A single checklist item after it was created or changed.</summary>
public sealed record OnboardingItemResponse
{
    public int Id { get; init; }
    public int VendorId { get; init; }
    public string? TaskCode { get; init; }
    public string Phase { get; init; } = "";
    public string TaskDescription { get; init; } = "";
    public int SortOrder { get; init; }
    public bool IsCompleted { get; init; }
    public int? CompletedByUserId { get; init; }
    public DateTime? CompletedAt { get; init; }
}
