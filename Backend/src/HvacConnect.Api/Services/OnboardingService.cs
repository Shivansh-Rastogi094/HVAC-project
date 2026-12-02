using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Two-phase vendor onboarding: checklist items, Phase 1 approval and final completion.</summary>
public sealed class OnboardingService(IUnitOfWork uow) : IOnboardingService
{
    // Items completed by the import / duplicate-review workflows rather than by hand.
    private static readonly HashSet<string> AutomaticMilestones = new(StringComparer.OrdinalIgnoreCase)
        { "vendor_profile", "imports_staged", "duplicates_resolved", "registry_committed", "quality_95" };

    public async Task<ServiceResult<IReadOnlyList<OnboardingListItemResponse>>> ListAsync(ClaimsPrincipal caller)
    {
        var vendorFilter = RolePolicies.VendorFilter(caller);
        var items = await uow.VendorOnboardingChecklists.Include(x => x.Vendor)
            .Where(x => vendorFilter == null || x.VendorId == vendorFilter)
            .OrderBy(x => x.SortOrder)
            .Select(x => new OnboardingListItemResponse
            {
                Id = x.Id, VendorId = x.VendorId, VendorCode = x.Vendor!.VendorCode, TaskCode = x.TaskCode, Phase = x.Phase,
                TaskDescription = x.TaskDescription, SortOrder = x.SortOrder, IsCompleted = x.IsCompleted,
                CompletedByUserId = x.CompletedByUserId, CompletedAt = x.CompletedAt
            }).ToListAsync();
        return ServiceResult<IReadOnlyList<OnboardingListItemResponse>>.Ok(items);
    }

    public async Task<ServiceResult<OnboardingItemResponse>> AddItemAsync(int vendorId, ChecklistCreateRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var vendor = await uow.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId);
        if (vendor is null) return ServiceError.NotFound();
        var phase = NormalizePhase(input.Phase);
        var description = InputValidator.ValidateRequiredText(input.TaskDescription, "Milestone description", 5, 250);
        if (phase is null) return ServiceError.Validation("phase", "Phase must be 1 or 2.");
        if (!description.isValid) return ServiceError.Validation("taskDescription", description.errorMessage);
        if (IsPhaseLocked(vendor, phase)) return ServiceError.Conflict($"{phase} is approved or the vendor is fully unified.");
        var order = (await uow.VendorOnboardingChecklists.Where(c => c.VendorId == vendorId && c.Phase == phase).MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1;
        var item = new VendorOnboardingChecklist { VendorId = vendorId, Phase = phase, TaskDescription = input.TaskDescription!.Trim(), SortOrder = order };
        uow.VendorOnboardingChecklists.Add(item);
        await uow.SaveChangesAsync();
        return ServiceResult<OnboardingItemResponse>.Created($"/api/onboarding/{item.Id}", item.ToOnboardingItemResponse());
    }

    public async Task<ServiceResult<OnboardingItemResponse>> UpdateItemAsync(int id, OnboardingUpdateRequest x)
    {
        var item = await uow.VendorOnboardingChecklists.Include(c => c.Vendor).FirstOrDefaultAsync(c => c.Id == id);
        if (item is null) return ServiceError.NotFound();
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId ?? x.CompletedByUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var vendor = item.Vendor!;
        if (IsPhaseLocked(vendor, item.Phase)) return ServiceError.Conflict($"{item.Phase} is approved or the vendor is fully unified.");
        if (x.TaskDescription is not null)
        {
            var validation = InputValidator.ValidateRequiredText(x.TaskDescription, "Milestone description", 5, 250);
            if (!validation.isValid) return ServiceError.Validation("taskDescription", validation.errorMessage);
            item.TaskDescription = x.TaskDescription.Trim();
        }
        if (x.IsCompleted.HasValue)
        {
            if (item.TaskCode is not null && AutomaticMilestones.Contains(item.TaskCode))
                return ServiceError.Conflict("Automatic checklist items must be completed by their underlying import or duplicate-review workflow.");
            if (item.Phase == "Phase 2" && !vendor.Phase1ApprovedAt.HasValue) return ServiceError.Conflict("Approve Phase 1 before changing Phase 2 milestones.");
            if (!x.IsCompleted.Value && item.TaskCode == "cutover_approval") { vendor.CutoverDate = null; vendor.OnboardingPhase = OnboardingPhase.Phase2_Planning; }
            if (x.IsCompleted.Value && item.TaskCode == "cutover_approval")
            {
                if (!x.CutoverDate.HasValue) return ServiceError.Validation("cutoverDate", "A cutover date is required to complete this milestone.");
                vendor.CutoverDate = x.CutoverDate; vendor.OnboardingPhase = OnboardingPhase.Phase2_Cutover;
            }
            item.IsCompleted = x.IsCompleted.Value;
            item.CompletedByUserId = item.IsCompleted ? actor.Id : null;
            item.CompletedAt = item.IsCompleted ? DateTime.UtcNow : null;
        }
        await uow.SaveChangesAsync();
        return ServiceResult<OnboardingItemResponse>.Ok(item.ToOnboardingItemResponse());
    }

    public async Task<ServiceResult<NoBody>> DeleteItemAsync(int id, int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var item = await uow.VendorOnboardingChecklists.Include(c => c.Vendor).FirstOrDefaultAsync(c => c.Id == id);
        if (item is null) return ServiceError.NotFound();
        if (item.Vendor is null || IsPhaseLocked(item.Vendor, item.Phase)) return ServiceError.Conflict("This onboarding phase is locked.");
        if (item.TaskCode is not null || item.IsCompleted) return ServiceError.Conflict("Only pending custom checklist items can be removed.");
        uow.VendorOnboardingChecklists.Remove(item);
        await uow.SaveChangesAsync();
        return ServiceResult<NoBody>.NoContent();
    }

    public async Task<ServiceResult<Phase1ApprovalResponse>> ApprovePhase1Async(int vendorId, ActingUserRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var vendor = await uow.Vendors.FindAsync(vendorId);
        if (vendor is null) return ServiceError.NotFound();
        if (vendor.Phase1ApprovedAt.HasValue) return ServiceError.Conflict("Phase 1 is already approved.");
        var items = await uow.VendorOnboardingChecklists.Where(c => c.VendorId == vendorId && c.Phase == "Phase 1").ToListAsync();
        if (items.Count == 0 || items.Any(c => !c.IsCompleted)) return ServiceError.Conflict("Complete every Phase 1 milestone before approval.");
        vendor.Phase1ApprovedAt = DateTime.UtcNow; vendor.Phase1ApprovedByUserId = actor.Id; vendor.OnboardingPhase = OnboardingPhase.Phase2_Planning;
        await uow.SaveChangesAsync();
        return ServiceResult<Phase1ApprovalResponse>.Ok(new Phase1ApprovalResponse
        {
            Id = vendor.Id, OnboardingPhase = vendor.OnboardingPhase, Phase1ApprovedAt = vendor.Phase1ApprovedAt, Phase1ApprovedByUserId = vendor.Phase1ApprovedByUserId
        });
    }

    public async Task<ServiceResult<VendorResponse>> CompleteAsync(int vendorId, ActingUserRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var vendor = await uow.Vendors.FindAsync(vendorId);
        if (vendor is null) return ServiceError.NotFound();
        if (!vendor.Phase1ApprovedAt.HasValue) return ServiceError.Conflict("Approve Phase 1 before finalizing the vendor.");
        if (vendor.OnboardingPhase == OnboardingPhase.Completed) return ServiceError.Conflict("Vendor onboarding is already complete.");
        var items = await uow.VendorOnboardingChecklists.Where(c => c.VendorId == vendorId && c.Phase == "Phase 2").ToListAsync();
        if (items.Count == 0 || items.Any(c => !c.IsCompleted)) return ServiceError.Conflict("Complete every Phase 2 milestone before finalizing.");
        vendor.OnboardingPhase = OnboardingPhase.Completed; vendor.Status = VendorStatus.Active; vendor.CompletedAt = DateTime.UtcNow; vendor.CompletedByUserId = actor.Id;
        await uow.SaveChangesAsync();
        return ServiceResult<VendorResponse>.Ok(vendor.ToVendorResponse());
    }

    private static string? NormalizePhase(string? phase) => phase?.Trim().ToLowerInvariant() switch
        { "1" or "phase 1" => "Phase 1", "2" or "phase 2" => "Phase 2", _ => null };

    private static bool IsPhaseLocked(Vendor vendor, string phase) =>
        vendor.OnboardingPhase == OnboardingPhase.Completed || phase == "Phase 1" && vendor.Phase1ApprovedAt.HasValue;
}
