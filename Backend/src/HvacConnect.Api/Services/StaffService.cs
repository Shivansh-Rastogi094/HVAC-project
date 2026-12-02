using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Field technicians and service coordinators.</summary>
public sealed class StaffService(IUnitOfWork uow, ITechnicianAvailabilityService availability) : IStaffService
{
    private static bool IsStaffRole(User actor) => actor.Role is UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator;

    public async Task<ServiceResult<IReadOnlyList<TechnicianListItemResponse>>> ListTechniciansAsync(int actingUserId, int? vendorId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null || !IsStaffRole(actor)) return ServiceError.Forbidden();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var query = uow.Users.Where(x => x.Role == UserRole.Technician).Include(x => x.Vendor).AsQueryable();
        // Vendor staff only see their own vendor's technicians.
        if (actor.Role == UserRole.VendorAdmin || actor.Role == UserRole.ServiceCoordinator && actor.VendorId.HasValue) query = query.Where(x => x.VendorId == actor.VendorId);
        if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
        var technicianIds = await query.Select(x => x.Id).ToListAsync();
        foreach (var technicianId in technicianIds) await availability.RefreshAsync(technicianId);
        var techs = await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.Id).Select(x => new TechnicianListItemResponse
        {
            Id = x.Id, EmployeeCode = x.EmployeeCode, FirstName = x.FirstName, LastName = x.LastName, Email = x.Email, PhoneNumber = x.PhoneNumber,
            Specialisation = x.Specialisation, AvailabilityStatus = x.AvailabilityStatus, VendorId = x.VendorId,
            VendorCode = x.Vendor == null ? null : x.Vendor.VendorCode, VendorName = x.Vendor == null ? null : x.Vendor.BrandName, IsActive = x.IsActive
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<TechnicianListItemResponse>>.Ok(techs);
    }

    public async Task<ServiceResult<StaffResponse>> CreateTechnicianAsync(TechnicianCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null || !IsStaffRole(actor)) return ServiceError.Forbidden();
        // Vendor Admins and Service Coordinators can only add technicians to their own vendor: it is taken from the
        // actor, and any vendor in the request is ignored. Only Super Admins (or staff with no vendor) choose one.
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var vendorId = actor.Role is UserRole.VendorAdmin or UserRole.ServiceCoordinator && actor.VendorId.HasValue ? actor.VendorId!.Value : x.VendorId;
        var email = x.Email?.Trim().ToLowerInvariant() ?? "";
        var firstName = InputValidator.ValidateStaffName(x.FirstName, "First name");
        if (!firstName.isValid) return ServiceError.Validation("firstName", firstName.errorMessage);
        var lastName = InputValidator.ValidateStaffName(x.LastName, "Last name");
        if (!lastName.isValid) return ServiceError.Validation("lastName", lastName.errorMessage);
        var emailValidation = InputValidator.ValidateEmail(email);
        if (!emailValidation.isValid) return ServiceError.Validation("email", emailValidation.errorMessage);
        var phoneValidation = InputValidator.ValidateIndianMobilePhone(x.PhoneNumber);
        if (!phoneValidation.isValid) return ServiceError.Validation("phoneNumber", phoneValidation.errorMessage);
        var passwordValidation = InputValidator.ValidatePassword(x.Password);
        if (!passwordValidation.isValid) return ServiceError.Validation("password", passwordValidation.errorMessage);
        if (string.IsNullOrWhiteSpace(x.Specialisation)) return ServiceError.Validation("specialisation", "Select a specialization.");
        if (await uow.Users.EmailExistsAsync(email)) return ServiceError.Conflict("An account with this email already exists.");
        if (!await uow.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive && v.Status == VendorStatus.Active))
            return ServiceError.BadRequest("Select an active vendor.");
        var employeeCode = string.IsNullOrWhiteSpace(x.EmployeeCode) ? $"TECH-{Guid.NewGuid():N}"[..13].ToUpperInvariant() : x.EmployeeCode.Trim();
        if (await uow.Users.AnyAsync(u => u.EmployeeCode == employeeCode)) return ServiceError.Conflict("An account with this employee code already exists.");
        var user = new User
        {
            FirstName = x.FirstName!.Trim(), LastName = x.LastName!.Trim(), Email = email, PasswordHash = PasswordService.HashPassword(x.Password!),
            PhoneNumber = x.PhoneNumber, VendorId = vendorId, Specialisation = x.Specialisation.Trim(), EmployeeCode = employeeCode,
            Role = UserRole.Technician, AvailabilityStatus = TechnicianAvailability.Available, IsActive = true
        };
        uow.Users.Add(user);
        await uow.SaveChangesAsync();
        return ServiceResult<StaffResponse>.Created($"/api/technicians/{user.Id}", user.ToStaffResponse());
    }

    public async Task<ServiceResult<TechnicianAvailabilityResponse>> UpdateAvailabilityAsync(
        int technicianId,
        TechnicianAvailabilityRequest request)
    {
        var actor = await uow.Users.GetActiveAsync(request.ActingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var technician = await uow.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == technicianId && u.Role == UserRole.Technician);
        if (technician is null) return ServiceError.NotFound();

        var canManage = actor.Role switch
        {
            UserRole.Technician => actor.Id == technician.Id,
            UserRole.SuperAdmin => true,
            UserRole.VendorAdmin => actor.VendorId.HasValue && actor.VendorId == technician.VendorId,
            _ => false
        };
        if (!canManage) return ServiceError.Forbidden();
        if (request.Availability is not (TechnicianAvailability.Available or TechnicianAvailability.OffDuty))
            return ServiceError.Validation("availability", "Choose Available or OffDuty; OnJob is determined by active tickets.");

        var changed = await uow.Users.Where(u => u.Id == technician.Id &&
                !uow.ServiceTickets.Any(t => t.AssignedTechnicianId == technician.Id &&
                    (t.Status == TicketStatus.Assigned || t.Status == TicketStatus.InProgress)))
            .ExecuteUpdateAsync(setters => setters.SetProperty(u => u.AvailabilityStatus, request.Availability.Value));
        if (changed == 0)
        {
            await availability.RefreshAsync(technician.Id);
            return ServiceError.Conflict("Availability cannot be changed while the technician has active tickets.");
        }

        return ServiceResult<TechnicianAvailabilityResponse>.Ok(
            new TechnicianAvailabilityResponse(technician.Id, request.Availability.Value));
    }

    public async Task<ServiceResult<TechnicianScheduleResponse>> GetScheduleAsync(int technicianId, int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        var tech = await uow.Users.Include(u => u.Vendor).FirstOrDefaultAsync(u => u.Id == technicianId && u.Role == UserRole.Technician);
        if (actor is null || tech is null) return ServiceError.NotFound();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var authorized = actor.Role switch
        {
            UserRole.Technician => actor.Id == tech.Id,
            UserRole.SuperAdmin or UserRole.ServiceCoordinator => true,
            UserRole.VendorAdmin => actor.VendorId == tech.VendorId,
            _ => false
        };
        if (!authorized) return ServiceError.Forbidden();
        await availability.RefreshAsync(technicianId);
        var now = DateTime.UtcNow;
        var jobs = await uow.ServiceTickets.Where(t => t.AssignedTechnicianId == technicianId && t.Status != TicketStatus.Closed)
            .Include(t => t.Customer).Include(t => t.SiteLocation).Include(t => t.Asset)
            .OrderBy(t => t.TargetResolutionAt).Select(t => new ScheduledJobResponse
            {
                Id = t.Id, TicketNumber = t.TicketNumber, Title = t.Title, Status = t.Status, Priority = t.Priority,
                TargetResponseAt = t.TargetResponseAt, TargetResolutionAt = t.TargetResolutionAt, CreatedAt = t.CreatedAt, ResolvedAt = t.ResolvedAt,
                CustomerName = t.Customer!.CustomerName, LocationName = t.SiteLocation!.SiteName, AssetTag = t.Asset!.AssetTag,
                SlaState = t.TargetResolutionAt.HasValue ? SlaCalculator.ComputeState(t.CreatedAt, t.TargetResolutionAt.Value, t.ResolvedAt, now) : SLAState.WithinSLA
            }).ToListAsync();
        var profile = new TechnicianProfileResponse
        {
            Id = tech.Id, EmployeeCode = tech.EmployeeCode, FirstName = tech.FirstName, LastName = tech.LastName, Email = tech.Email,
            PhoneNumber = tech.PhoneNumber, VendorId = tech.VendorId, VendorName = tech.Vendor?.BrandName, Specialisation = tech.Specialisation,
            Availability = tech.AvailabilityStatus.ToString(), IsActive = tech.IsActive
        };
        return ServiceResult<TechnicianScheduleResponse>.Ok(new TechnicianScheduleResponse(profile, jobs.Count, jobs));
    }

    public async Task<ServiceResult<IReadOnlyList<CoordinatorListItemResponse>>> ListCoordinatorsAsync(int actingUserId, int? vendorId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin)) return ServiceError.Forbidden();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var query = uow.Users.Where(x => x.Role == UserRole.ServiceCoordinator).Include(x => x.Vendor).AsQueryable();
        if (actor.Role == UserRole.VendorAdmin) query = query.Where(x => x.VendorId == actor.VendorId);
        if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
        var coordinators = await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName).ThenBy(x => x.Id).Select(x => new CoordinatorListItemResponse
        {
            Id = x.Id, FirstName = x.FirstName, LastName = x.LastName, Email = x.Email, PhoneNumber = x.PhoneNumber, VendorId = x.VendorId,
            VendorCode = x.Vendor == null ? null : x.Vendor.VendorCode, VendorName = x.Vendor == null ? null : x.Vendor.BrandName,
            IsActive = x.IsActive, CreatedAt = x.CreatedAt
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<CoordinatorListItemResponse>>.Ok(coordinators);
    }

    public async Task<ServiceResult<StaffResponse>> CreateCoordinatorAsync(CoordinatorCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin)) return ServiceError.Forbidden();
        // A Vendor Admin's coordinators always belong to their own vendor; any vendor in the request is ignored.
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        var vendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId!.Value : x.VendorId;
        var email = x.Email?.Trim().ToLowerInvariant() ?? "";
        var firstName = InputValidator.ValidateStaffName(x.FirstName, "First name");
        if (!firstName.isValid) return ServiceError.Validation("firstName", firstName.errorMessage);
        var lastName = InputValidator.ValidateStaffName(x.LastName, "Last name");
        if (!lastName.isValid) return ServiceError.Validation("lastName", lastName.errorMessage);
        var emailValidation = InputValidator.ValidateEmail(email);
        if (!emailValidation.isValid) return ServiceError.Validation("email", emailValidation.errorMessage);
        var phoneValidation = InputValidator.ValidateOptionalPhone(x.PhoneNumber);
        if (!phoneValidation.isValid) return ServiceError.Validation("phoneNumber", phoneValidation.errorMessage);
        var passwordValidation = InputValidator.ValidatePassword(x.Password);
        if (!passwordValidation.isValid) return ServiceError.Validation("password", passwordValidation.errorMessage);
        if (await uow.Users.EmailExistsAsync(email)) return ServiceError.Conflict("An account with this email already exists.");
        var vendor = await uow.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId && v.IsActive && v.Status == VendorStatus.Active);
        if (vendor is null) return ServiceError.BadRequest("Select an active vendor.");
        var user = new User
        {
            FirstName = x.FirstName!, LastName = x.LastName!, Email = email, PasswordHash = PasswordService.HashPassword(x.Password!),
            PhoneNumber = string.IsNullOrWhiteSpace(x.PhoneNumber) ? null : x.PhoneNumber.Trim(), VendorId = vendor.Id,
            Role = UserRole.ServiceCoordinator, IsActive = true
        };
        uow.Users.Add(user);
        await uow.SaveChangesAsync();
        return ServiceResult<StaffResponse>.Created($"/api/coordinators/{user.Id}", user.ToStaffResponse(vendor.BrandName, vendor.VendorCode));
    }
}
