using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Api.Models.Responses;

public sealed record ImportJobListItemResponse
{
    public int Id { get; init; }
    public string JobCode { get; init; } = "";
    public string EntityType { get; init; } = "";
    public ImportJobStatus Status { get; init; }
    public string OriginalFileName { get; init; } = "";
    public int TotalRows { get; init; }
    public int ValidRows { get; init; }
    public int WarningRows { get; init; }
    public int ErrorRows { get; init; }
    public int DuplicateRows { get; init; }
    public DateTime CreatedAt { get; init; }
    public string VendorName { get; init; } = "";
}

/// <summary>Result of staging an uploaded file: the new job plus the detected headers and first row.</summary>
public sealed record ImportUploadedResponse
{
    public int Id { get; init; }
    public string JobCode { get; init; } = "";
    public int TotalRows { get; init; }
    public ImportJobStatus Status { get; init; }
    public string[] Headers { get; init; } = [];
    public Dictionary<string, string>? Sample { get; init; }
}

public sealed record ImportIssueResponse(int RowNumber, string Message);

public sealed record ImportValidationResponse
{
    public int Id { get; init; }
    public string JobCode { get; init; } = "";
    public ImportJobStatus Status { get; init; }
    public int TotalRows { get; init; }
    public int ValidRows { get; init; }
    public int ErrorRows { get; init; }
    public int WarningRows { get; init; }
    public int DuplicateRows { get; init; }
    public IReadOnlyList<ImportIssueResponse> Issues { get; init; } = [];
}

public sealed record ImportJobUpdatedResponse
{
    public int Id { get; init; }
    public string JobCode { get; init; } = "";
    public ImportJobStatus Status { get; init; }
    public string? MappingConfigJson { get; init; }
}

public sealed record ImportCommittedResponse(int Id, string JobCode, string Status, int RecordsCreated);

public sealed record DuplicateCandidateResponse
{
    public int Id { get; init; }
    public string DuplicateCode { get; init; } = "";
    public string EntityType { get; init; } = "";
    public string CandidateName { get; init; } = "";
    public string? AccountNumber { get; init; }
    public string? Email { get; init; }
    public string? Phone { get; init; }
    public string? Address { get; init; }
    public short ConfidenceScore { get; init; }
    public DuplicateConfidenceLevel ConfidenceLevel { get; init; }
    public string MatchReason { get; init; } = "";
    public string ExistingCustomer { get; init; } = "";
    public string? ExistingEmail { get; init; }
    public string? ExistingPhone { get; init; }
    public string? ExistingAddress { get; init; }
    public IReadOnlyList<string> ExistingAccounts { get; init; } = [];
    public DuplicateDecision Decision { get; init; }
}

public sealed record DuplicateDecisionResponse
{
    public int Id { get; init; }
    public DuplicateDecision Decision { get; init; }
    public string? ReviewNotes { get; init; }
    public DateTime? ReviewedAt { get; init; }
    public string? MatchOutcome { get; init; }
    public ImportJobStatus Status { get; init; }
    public int UpdatedRows { get; init; }
    public int SkippedRows { get; init; }
    public int DuplicateRows { get; init; }
}
