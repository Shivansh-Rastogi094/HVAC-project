using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.ConsoleApp;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Review queue for import rows that look like existing customers, sites or assets.</summary>
public sealed class DuplicateService(IUnitOfWork uow) : IDuplicateService
{
    public async Task<ServiceResult<IReadOnlyList<DuplicateCandidateResponse>>> ListPendingAsync(ClaimsPrincipal caller)
    {
        var vendorFilter = RolePolicies.VendorFilter(caller);
        var candidates = await uow.DuplicateCandidates.Include(x => x.ExistingCanonicalCustomer!).ThenInclude(c => c.BrandAccounts).ThenInclude(a => a.Vendor)
            .Where(x => x.Decision == DuplicateDecision.PendingReview && (vendorFilter == null || x.CandidateVendorId == vendorFilter))
            .Select(x => new DuplicateCandidateResponse
            {
                Id = x.Id, DuplicateCode = x.DuplicateCode, EntityType = x.EntityType, CandidateName = x.CandidateName, AccountNumber = x.AccountNumber, Email = x.Email,
                Phone = x.Phone, Address = x.Address, ConfidenceScore = x.ConfidenceScore, ConfidenceLevel = x.ConfidenceLevel, MatchReason = x.MatchReason,
                ExistingCustomer = x.ExistingCanonicalCustomer!.CustomerName, ExistingEmail = x.ExistingCanonicalCustomer!.PrimaryContactEmail,
                ExistingPhone = x.ExistingCanonicalCustomer!.PrimaryContactPhone, ExistingAddress = x.ExistingCanonicalCustomer!.BillingAddress,
                // Every vendor that already has their own account linked to this canonical customer,
                // so the reviewer can see who else is already servicing them instead of a blanket
                // "not applicable" — a canonical customer has no single account number of its own,
                // but it can have one or more per-vendor accounts.
                ExistingAccounts = x.ExistingCanonicalCustomer!.BrandAccounts
                    .Select(a => (a.Vendor != null ? a.Vendor.BrandName : "Vendor") + ": " + a.LocalAccountNumber)
                    .ToList(),
                Decision = x.Decision
            }).ToListAsync();
        return ServiceResult<IReadOnlyList<DuplicateCandidateResponse>>.Ok(candidates);
    }

    public async Task<ServiceResult<DuplicateDecisionResponse>> DecideAsync(int id, DuplicateDecisionRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId ?? x.UserId);
        if (actor is null || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin)) return ServiceError.Forbidden();
        var candidate = await uow.DuplicateCandidates.Include(c => c.ImportJob).Include(c => c.ImportRow).Include(c => c.ExistingCanonicalCustomer)
            .FirstOrDefaultAsync(c => c.Id == id);
        if (candidate is null) return ServiceError.NotFound();
        if (actor.Role == UserRole.VendorAdmin && actor.VendorId != candidate.CandidateVendorId) return ServiceError.Forbidden();
        if (candidate.Decision != DuplicateDecision.PendingReview) return ServiceError.Conflict("This duplicate candidate has already been reviewed.");
        if (x.Decision == DuplicateDecision.PendingReview) return ServiceError.BadRequest("Choose a final review decision.");
        var job = candidate.ImportJob;
        var row = candidate.ImportRow;
        if (job is null || row is null) return ServiceError.Conflict("The candidate is missing its staged import row.");

        var data = VendorImportPipeline.Deserialize(row.MappedDataJson);
        var vendor = await uow.Vendors.FindAsync(job.VendorId);
        await using var tx = await uow.BeginTransactionAsync();
        switch (x.Decision)
        {
            case DuplicateDecision.LinkedToCustomer:
                await VendorImportPipeline.AcceptAsync(uow.Context, candidate, data, vendor);
                row.MatchOutcome = "ExistingChanged"; job.UpdatedRows++;
                break;
            case DuplicateDecision.KeepSeparate:
                await VendorImportPipeline.KeepSeparateAsync(uow.Context, candidate, data, vendor);
                row.MatchOutcome = "New";
                break;
            case DuplicateDecision.Skipped or DuplicateDecision.Deferred:
                row.MatchOutcome = x.Action?.Equals("R", StringComparison.OrdinalIgnoreCase) == true ? "ExistingUnchanged" : "Skipped";
                job.SkippedRows++;
                break;
            default:
                return ServiceError.BadRequest("Unsupported duplicate decision.");
        }
        candidate.Decision = x.Decision; candidate.ReviewNotes = x.Notes; candidate.ReviewedByUserId = actor.Id; candidate.ReviewedAt = DateTime.UtcNow;
        row.IsProcessed = true;
        // The row was only flagged "Warning" because of this now-resolved duplicate match;
        // it passed every other validation rule, so it counts as valid again.
        row.ValidationStatus = "Valid";
        var hasPending = await uow.DuplicateCandidates.AnyAsync(c => c.ImportJobId == job.Id && c.Decision == DuplicateDecision.PendingReview && c.Id != candidate.Id);
        job.DuplicateRows = await uow.DuplicateCandidates.CountAsync(c => c.ImportJobId == job.Id);
        // ValidRows/WarningRows were frozen at validation time; resolving a duplicate changes a
        // row's status, so recompute them here too, or the 95%-valid quality check (and the
        // "Valid" / "Warnings" counts shown in the UI) would understate progress forever.
        job.ValidRows = await uow.ImportRows.CountAsync(r => r.ImportJobId == job.Id && r.ValidationStatus == "Valid");
        job.WarningRows = await uow.ImportRows.CountAsync(r => r.ImportJobId == job.Id && r.ValidationStatus == "Warning");
        if (!hasPending) job.Status = job.ErrorRows > 0 ? ImportJobStatus.Mapped : ImportJobStatus.Validated;
        await uow.SaveChangesAsync();
        await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(uow.Context, job.VendorId, actor.Id);
        await tx.CommitAsync();
        return ServiceResult<DuplicateDecisionResponse>.Ok(new DuplicateDecisionResponse
        {
            Id = candidate.Id, Decision = candidate.Decision, ReviewNotes = candidate.ReviewNotes, ReviewedAt = candidate.ReviewedAt,
            MatchOutcome = row.MatchOutcome, Status = job.Status, UpdatedRows = job.UpdatedRows, SkippedRows = job.SkippedRows, DuplicateRows = job.DuplicateRows
        });
    }
}
