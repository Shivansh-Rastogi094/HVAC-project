using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

public sealed class VendorService(IUnitOfWork uow) : IVendorService
{
    // Checklist created for every new vendor; "Auto" items are ticked by the import / duplicate-review workflows.
    private static readonly (string Code, string Phase, string Description, int Order, bool Auto)[] ChecklistTemplate =
    [
        ("vendor_profile", "Phase 1", "Vendor profile and primary contact recorded", 1, true),
        ("imports_staged", "Phase 1", "Customer, site and asset import jobs staged with confirmed mappings", 2, true),
        ("duplicates_resolved", "Phase 1", "All imported duplicate candidates reviewed and resolved", 3, true),
        ("registry_committed", "Phase 1", "Customer, site and asset records committed to the registry", 4, true),
        ("coexistence_verified", "Phase 1", "Coexistence verified; legacy system remains primary", 5, false),
        ("quality_95", "Phase 2", "At least 95% of customer, site, and asset data is valid", 1, true),
        ("cutover_approval", "Phase 2", "Cutover date and business approval recorded", 2, false),
        ("technician_readiness", "Phase 2", "Technicians have completed training and a sample ticket", 3, false),
        ("reconciliation", "Phase 2", "Final customer, site, and asset data review completed", 4, false),
        ("production_cutover", "Phase 2", "Vendor is ready to handle live service work in HVAC Connect", 5, false)
    ];

    public async Task<ServiceResult<IReadOnlyList<VendorListItemResponse>>> ListAsync(ClaimsPrincipal caller)
    {
        var showContacts = RolePolicies.IsStaff(caller);
        var vendors = await uow.Vendors.OrderBy(x => x.BrandName).Select(x => new VendorListItemResponse
        {
            Id = x.Id, VendorCode = x.VendorCode, BrandName = x.BrandName, Region = x.Region, Status = x.Status, OnboardingPhase = x.OnboardingPhase,
            PrimaryContactName = showContacts ? x.PrimaryContactName : null, PrimaryContactEmail = showContacts ? x.PrimaryContactEmail : null,
            PrimaryContactPhone = showContacts ? x.PrimaryContactPhone : null, IsActive = x.IsActive
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<VendorListItemResponse>>.Ok(vendors);
    }

    public async Task<ServiceResult<VendorDetailResponse>> GetAsync(int id, ClaimsPrincipal caller)
    {
        if (!RolePolicies.IsStaff(caller) || !RolePolicies.CanAccessVendor(caller, id)) return ServiceError.Forbidden();
        var v = await uow.Vendors.Include(x => x.Checklists).FirstOrDefaultAsync(x => x.Id == id);
        if (v is null) return ServiceError.NotFound();
        return ServiceResult<VendorDetailResponse>.Ok(new VendorDetailResponse
        {
            Id = v.Id, VendorCode = v.VendorCode, BrandName = v.BrandName, Region = v.Region, Status = v.Status, OnboardingPhase = v.OnboardingPhase,
            Checklists = v.Checklists.OrderBy(c => c.Phase).ThenBy(c => c.SortOrder).Select(c => new ChecklistItemSummaryResponse
            {
                Id = c.Id, TaskCode = c.TaskCode, Phase = c.Phase, TaskDescription = c.TaskDescription, SortOrder = c.SortOrder,
                IsCompleted = c.IsCompleted, CompletedByUserId = c.CompletedByUserId, CompletedAt = c.CompletedAt
            }).ToList()
        });
    }

    public async Task<ServiceResult<VendorCreatedResponse>> CreateAsync(VendorCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var name = x.BrandName?.Trim() ?? "";
        var region = x.Region?.Trim() ?? "";
        if (!InputValidator.ValidateOrganizationName(name, "Vendor name", 2, 150).isValid || region.Length is < 2 or > 100)
            return ServiceError.Validation("vendor", "Vendor name must be 2–150 characters; region must be 2–100 characters.");
        var contactName = InputValidator.ValidateContactName(x.PrimaryContactName, "Primary contact name", required: false);
        var contactEmail = InputValidator.ValidateEmail(x.PrimaryContactEmail);
        var contactPhone = InputValidator.ValidatePhone(x.PrimaryContactPhone);
        if (!contactName.isValid || !contactEmail.isValid || !contactPhone.isValid)
            return ServiceError.Validation("primaryContact", "Enter a valid contact name, contact email, and 10-digit contact phone.");
        if (string.IsNullOrWhiteSpace(x.AdminEmail)) return ServiceError.Validation("admin", "An initial Vendor Admin login is required.");
        var adminEmail = x.AdminEmail.Trim().ToLowerInvariant();
        if (!InputValidator.ValidateEmail(x.AdminEmail).isValid || !InputValidator.ValidatePassword(x.AdminPassword).isValid ||
            !InputValidator.ValidatePersonName(x.AdminFirstName, "Admin first name").isValid || !InputValidator.ValidatePersonName(x.AdminLastName, "Admin last name").isValid)
            return ServiceError.Validation("admin", "A valid admin first/last name, email, and strong password are required.");
        if (await uow.Users.EmailExistsAsync(adminEmail)) return ServiceError.Conflict("An account with this admin email already exists.");

        // Vendor code: up to three initials of the brand name plus a random number, e.g. "BCC-417".
        var prefix = new string(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.FirstOrDefault()).Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
        if (prefix.Length < 3) prefix = (prefix + "VND")[..3];
        string code;
        do { code = $"{prefix}-{Random.Shared.Next(100, 1000)}"; } while (await uow.Vendors.AnyAsync(v => v.VendorCode == code));

        var vendor = new Vendor
        {
            VendorCode = code, BrandName = name, Region = region,
            LegalEntityName = string.IsNullOrWhiteSpace(x.LegalEntityName) ? name + " LLC" : x.LegalEntityName.Trim(),
            PrimaryContactName = x.PrimaryContactName, PrimaryContactEmail = x.PrimaryContactEmail, PrimaryContactPhone = x.PrimaryContactPhone,
            Status = VendorStatus.Active, OnboardingPhase = OnboardingPhase.Phase1_Coexist, IsActive = true
        };
        var now = DateTime.UtcNow;
        await using var tx = await uow.BeginTransactionAsync();
        uow.Vendors.Add(vendor);
        await uow.SaveChangesAsync();
        uow.VendorOnboardingChecklists.AddRange(ChecklistTemplate.Select(t => new VendorOnboardingChecklist
        {
            VendorId = vendor.Id, TaskCode = t.Code, Phase = t.Phase, TaskDescription = t.Description, SortOrder = t.Order,
            IsCompleted = t.Code == "vendor_profile", CompletedByUserId = t.Code == "vendor_profile" ? actor.Id : null,
            CompletedAt = t.Code == "vendor_profile" ? now : null
        }));
        uow.Users.Add(new User
        {
            Email = adminEmail, FirstName = x.AdminFirstName!.Trim(), LastName = x.AdminLastName!.Trim(),
            PasswordHash = PasswordService.HashPassword(x.AdminPassword!), Role = UserRole.VendorAdmin, VendorId = vendor.Id, IsActive = true
        });
        await uow.SaveChangesAsync();
        await tx.CommitAsync();
        return ServiceResult<VendorCreatedResponse>.Created($"/api/vendors/{vendor.Id}", new VendorCreatedResponse
        {
            Id = vendor.Id, VendorCode = vendor.VendorCode, BrandName = vendor.BrandName, Region = vendor.Region,
            Status = vendor.Status, OnboardingPhase = vendor.OnboardingPhase, AdminCreated = true
        });
    }

    public async Task<ServiceResult<VendorResponse>> UpdateAsync(int id, VendorUpdateRequest x)
    {
        var vendor = await uow.Vendors.FindAsync(id);
        if (vendor is null) return ServiceError.NotFound();
        if (x.OnboardingPhase.HasValue) vendor.OnboardingPhase = x.OnboardingPhase.Value;
        if (x.Status.HasValue) vendor.Status = x.Status.Value;
        if (x.CutoverDate.HasValue) vendor.CutoverDate = x.CutoverDate;
        await uow.SaveChangesAsync();
        return ServiceResult<VendorResponse>.Ok(vendor.ToVendorResponse());
    }

    public async Task<ServiceResult<StaffResponse>> CreateVendorAdminAsync(int vendorId, VendorAdminCreateRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor?.Role != UserRole.SuperAdmin) return ServiceError.Forbidden();
        var vendor = await uow.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId && v.IsActive);
        if (vendor is null) return ServiceError.BadRequest("Select an active vendor.");
        var email = input.Email?.Trim().ToLowerInvariant() ?? "";
        var errors = new Dictionary<string, string[]>();
        var first = InputValidator.ValidatePersonName(input.FirstName, "First name");
        var last = InputValidator.ValidatePersonName(input.LastName, "Last name");
        var validEmail = InputValidator.ValidateEmail(email);
        var password = InputValidator.ValidatePassword(input.Password);
        if (!first.isValid) errors["firstName"] = [first.errorMessage];
        if (!last.isValid) errors["lastName"] = [last.errorMessage];
        if (!validEmail.isValid) errors["email"] = [validEmail.errorMessage];
        if (!password.isValid) errors["password"] = [password.errorMessage];
        if (errors.Count > 0) return ServiceError.Validation(errors);
        if (await uow.Users.EmailExistsAsync(email)) return ServiceError.Conflict("An account with this email already exists.");
        var user = new User
        {
            FirstName = input.FirstName!.Trim(), LastName = input.LastName!.Trim(), Email = email,
            PasswordHash = PasswordService.HashPassword(input.Password!), Role = UserRole.VendorAdmin, VendorId = vendorId, IsActive = true
        };
        uow.Users.Add(user);
        await uow.SaveChangesAsync();
        return ServiceResult<StaffResponse>.Created($"/api/auth/me/{user.Id}", user.ToStaffResponse(vendor.BrandName, vendor.VendorCode));
    }
}
