using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Responses;

/// <summary>A row of the ticket register (GET /tickets).</summary>
public sealed record TicketListItemResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public TicketPriority Priority { get; init; }
    public TicketStatus Status { get; init; }
    /// <summary>Recomputed from the deadlines at request time.</summary>
    public SLAState SLAState { get; init; }
    public int CanonicalCustomerId { get; init; }
    public string CustomerName { get; init; } = "";
    public string CustomerCode { get; init; } = "";
    public int SiteLocationId { get; init; }
    public string SiteCode { get; init; } = "";
    public string LocationName { get; init; } = "";
    public int AssetEquipmentId { get; init; }
    public string AssetTag { get; init; } = "";
    public AssetCategory AssetCategory { get; init; }
    public string AssetManufacturer { get; init; } = "";
    public string? AssetModel { get; init; }
    public string? AssetSerial { get; init; }
    public string? AssetRefrigerant { get; init; }
    public int? VendorId { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public int? RaisedByUserId { get; init; }
    public string? RaisedBy { get; init; }
    public int? AssignedTechnicianId { get; init; }
    public string? TechnicianName { get; init; }
    public int? OwnerCoordinatorId { get; init; }
    public string? OwnerCoordinator { get; init; }
    public DateTime? ClaimedAt { get; init; }
    public int? AssignedByUserId { get; init; }
    public DateTime? AssignedAt { get; init; }
    public DateTime? TargetResolutionAt { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public string? ResolutionNotes { get; init; }
    public DateTime CreatedAt { get; init; }
}

/// <summary>One ticket with its comment thread (GET /tickets/{id}).</summary>
public sealed record TicketDetailResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public TicketPriority Priority { get; init; }
    public TicketStatus Status { get; init; }
    public SLAState SLAState { get; init; }
    public string? ResolutionNotes { get; init; }
    public int CanonicalCustomerId { get; init; }
    public string? CustomerName { get; init; }
    public int SiteLocationId { get; init; }
    public string? SiteName { get; init; }
    public int AssetEquipmentId { get; init; }
    public string? AssetTag { get; init; }
    public AssetCategory? AssetCategory { get; init; }
    public string? AssetManufacturer { get; init; }
    public string? AssetModel { get; init; }
    public string? AssetSerial { get; init; }
    public string? AssetRefrigerant { get; init; }
    public int? OwnerCoordinatorId { get; init; }
    public string? OwnerCoordinator { get; init; }
    public int? AssignedTechnicianId { get; init; }
    public string? Technician { get; init; }
    public int? AssignedByUserId { get; init; }
    public string? AssignedBy { get; init; }
    public DateTime? AssignedAt { get; init; }
    public IEnumerable<TicketCommentResponse> Comments { get; init; } = [];
}

public sealed record TicketCommentResponse
{
    public int Id { get; init; }
    public int TicketId { get; init; }
    public string Author { get; init; } = "";
    public string Role { get; init; } = "";
    public string CommentType { get; init; } = "";
    public string Text { get; init; } = "";
    public bool IsInternal { get; init; }
    public DateTime Time { get; init; }
}

/// <summary>A comment in the cross-ticket feed (GET /comments); ticketId is the ticket number.</summary>
public sealed record CommentFeedItemResponse
{
    public int Id { get; init; }
    public string TicketId { get; init; } = "";
    public string Author { get; init; } = "";
    public string Role { get; init; } = "";
    public string CommentType { get; init; } = "";
    public DateTime Time { get; init; }
    public string Text { get; init; } = "";
    public bool IsInternal { get; init; }
}

public sealed record CommentCreatedResponse
{
    public int Id { get; init; }
    public int TicketId { get; init; }
    public int AuthorUserId { get; init; }
    public string CommentType { get; init; } = "";
    public string CommentText { get; init; } = "";
    public bool IsInternalOnly { get; init; }
    public DateTime CreatedAt { get; init; }
}

public sealed record TicketCreatedResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public TicketStatus Status { get; init; }
    public TicketPriority Priority { get; init; }
    public int CanonicalCustomerId { get; init; }
    public int SiteLocationId { get; init; }
    public int AssetEquipmentId { get; init; }
    public int? VendorId { get; init; }
    public DateTime? TargetResponseAt { get; init; }
    public DateTime? TargetResolutionAt { get; init; }
}

/// <summary>Full ticket record (scalar fields), returned by PATCH /tickets/{id}.</summary>
public sealed record TicketResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public int CanonicalCustomerId { get; init; }
    public int SiteLocationId { get; init; }
    public int? VendorId { get; init; }
    public int AssetEquipmentId { get; init; }
    public string Title { get; init; } = "";
    public string? Description { get; init; }
    public TicketPriority Priority { get; init; }
    public TicketStatus Status { get; init; }
    public int? RaisedByUserId { get; init; }
    public int? OwnerCoordinatorId { get; init; }
    public DateTime? ClaimedAt { get; init; }
    public int? AssignedTechnicianId { get; init; }
    public int? AssignedByUserId { get; init; }
    public DateTime? AssignedAt { get; init; }
    public DateTime? ScheduledStartAt { get; init; }
    public DateTime? RespondedAt { get; init; }
    public DateTime? TargetResponseAt { get; init; }
    public DateTime? TargetResolutionAt { get; init; }
    public SLAState SLAState { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public string? ResolutionNotes { get; init; }
    public DateTime CreatedAt { get; init; }
    public DateTime? UpdatedAt { get; init; }
}

public sealed record TicketClaimResponse(int TicketId, int OwnerCoordinatorId, DateTime ClaimedAt);

public sealed record TicketReopenResponse(int TicketId, string Status);

public sealed record TicketAssignmentResponse
{
    public int Id { get; init; }
    public string TicketNumber { get; init; } = "";
    public TicketStatus Status { get; init; }
    public int? VendorId { get; init; }
    public int? AssignedTechnicianId { get; init; }
    public int? AssignedByUserId { get; init; }
    public DateTime? AssignedAt { get; init; }
}

public sealed record TicketStatusResponse
{
    public int Id { get; init; }
    public TicketStatus Status { get; init; }
    public string? ResolutionNotes { get; init; }
    public DateTime? ResolvedAt { get; init; }
    public DateTime? ClosedAt { get; init; }
    public SLAState SLAState { get; init; }
}
