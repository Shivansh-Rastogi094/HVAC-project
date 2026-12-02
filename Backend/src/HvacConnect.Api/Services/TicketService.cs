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

/// <summary>Service-ticket lifecycle: raise, claim/take over, assign, progress, resolve, close and reopen.</summary>
public sealed class TicketService(IUnitOfWork uow, ITechnicianAvailabilityService availability) : ITicketService
{
    public async Task<ServiceResult<IReadOnlyList<TicketListItemResponse>>> ListAsync(int actingUserId, TicketQuery filter)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        IQueryable<ServiceTicket> query = uow.ServiceTickets;
        if (actor.Role == UserRole.EndUser) query = query.Where(t => t.CanonicalCustomerId == actor.CustomerId);
        else if (actor.Role == UserRole.Technician) query = query.Where(t => t.AssignedTechnicianId == actor.Id);
        else if (actor.Role == UserRole.VendorAdmin) query = query.Where(t => t.VendorId == actor.VendorId);
        else if (filter.MyClaimed == true) query = query.Where(t => t.OwnerCoordinatorId == actor.Id && t.Status != TicketStatus.Closed);
        if (filter.OwnerCoordinatorId.HasValue) query = query.Where(t => t.OwnerCoordinatorId == filter.OwnerCoordinatorId);
        if (filter.AssignedTechnicianId.HasValue) query = query.Where(t => t.AssignedTechnicianId == filter.AssignedTechnicianId);
        if (filter.VendorId.HasValue) query = query.Where(t => t.VendorId == filter.VendorId);
        if (filter.UnclaimedOnly == true) query = query.Where(t => t.OwnerCoordinatorId == null && t.Status != TicketStatus.Closed);
        if (filter.Status.HasValue) query = query.Where(t => t.Status == filter.Status);

        // Newest first; ties broken by id so the order is stable.
        var rows = await query.OrderByDescending(x => x.CreatedAt).ThenByDescending(x => x.Id).Select(x => new TicketListItemResponse
        {
            Id = x.Id, TicketNumber = x.TicketNumber, Title = x.Title, Description = x.Description, Priority = x.Priority, Status = x.Status,
            SLAState = x.SLAState, CanonicalCustomerId = x.CanonicalCustomerId, CustomerName = x.Customer!.CustomerName,
            CustomerCode = x.Customer.CanonicalCode, SiteLocationId = x.SiteLocationId, SiteCode = x.SiteLocation!.SiteCode,
            LocationName = x.SiteLocation.SiteName, AssetEquipmentId = x.AssetEquipmentId, AssetTag = x.Asset!.AssetTag,
            AssetCategory = x.Asset.Category, AssetManufacturer = x.Asset.Manufacturer, AssetModel = x.Asset.ModelNumber,
            AssetSerial = x.Asset.SerialNumber, AssetRefrigerant = x.Asset.RefrigerantType, VendorId = x.VendorId,
            VendorCode = x.Vendor == null ? null : x.Vendor.VendorCode, VendorName = x.Vendor == null ? null : x.Vendor.BrandName,
            RaisedByUserId = x.RaisedByUserId, RaisedBy = x.RaisedByUser == null ? null : x.RaisedByUser.FirstName + " " + x.RaisedByUser.LastName,
            AssignedTechnicianId = x.AssignedTechnicianId,
            TechnicianName = x.AssignedTechnician == null ? null : x.AssignedTechnician.FirstName + " " + x.AssignedTechnician.LastName,
            OwnerCoordinatorId = x.OwnerCoordinatorId,
            OwnerCoordinator = x.OwnerCoordinator == null ? null : x.OwnerCoordinator.FirstName + " " + x.OwnerCoordinator.LastName,
            ClaimedAt = x.ClaimedAt, AssignedByUserId = x.AssignedByUserId, AssignedAt = x.AssignedAt, TargetResolutionAt = x.TargetResolutionAt,
            ResolvedAt = x.ResolvedAt, ResolutionNotes = x.ResolutionNotes, CreatedAt = x.CreatedAt
        }).ToListAsync();
        var now = DateTime.UtcNow;
        // The stored SLA state can be stale; recompute it from the deadlines.
        var result = rows.Select(t => t.TargetResolutionAt.HasValue
            ? t with { SLAState = SlaCalculator.ComputeState(t.CreatedAt, t.TargetResolutionAt.Value, t.ResolvedAt, now) } : t).ToList();
        return ServiceResult<IReadOnlyList<TicketListItemResponse>>.Ok(result);
    }

    public async Task<ServiceResult<TicketDetailResponse>> GetAsync(int id, int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var t = await uow.ServiceTickets.Include(x => x.Customer).Include(x => x.SiteLocation).Include(x => x.Asset).Include(x => x.Vendor)
            .Include(x => x.OwnerCoordinator).Include(x => x.AssignedTechnician).Include(x => x.AssignedByUser)
            .Include(x => x.Comments).ThenInclude(x => x.AuthorUser).FirstOrDefaultAsync(x => x.Id == id);
        if (t is null) return ServiceError.NotFound();
        var visible = actor.Role switch
        {
            UserRole.EndUser => t.CanonicalCustomerId == actor.CustomerId,
            UserRole.Technician => t.AssignedTechnicianId == actor.Id,
            UserRole.VendorAdmin => actor.VendorId.HasValue && t.VendorId == actor.VendorId.Value,
            _ => true
        };
        if (!visible) return ServiceError.NotFound();
        var now = DateTime.UtcNow;
        return ServiceResult<TicketDetailResponse>.Ok(new TicketDetailResponse
        {
            Id = t.Id, TicketNumber = t.TicketNumber, Title = t.Title, Description = t.Description, Priority = t.Priority, Status = t.Status,
            SLAState = t.TargetResolutionAt.HasValue ? SlaCalculator.ComputeState(t.CreatedAt, t.TargetResolutionAt.Value, t.ResolvedAt, now) : t.SLAState,
            ResolutionNotes = t.ResolutionNotes, CanonicalCustomerId = t.CanonicalCustomerId, CustomerName = t.Customer?.CustomerName,
            SiteLocationId = t.SiteLocationId, SiteName = t.SiteLocation?.SiteName, AssetEquipmentId = t.AssetEquipmentId,
            AssetTag = t.Asset?.AssetTag, AssetCategory = t.Asset?.Category, AssetManufacturer = t.Asset?.Manufacturer,
            AssetModel = t.Asset?.ModelNumber, AssetSerial = t.Asset?.SerialNumber, AssetRefrigerant = t.Asset?.RefrigerantType,
            OwnerCoordinatorId = t.OwnerCoordinatorId, OwnerCoordinator = FullName(t.OwnerCoordinator),
            AssignedTechnicianId = t.AssignedTechnicianId, Technician = FullName(t.AssignedTechnician),
            AssignedByUserId = t.AssignedByUserId, AssignedBy = FullName(t.AssignedByUser), AssignedAt = t.AssignedAt,
            // Customers never see internal-only notes.
            Comments = t.Comments.Where(c => actor.Role != UserRole.EndUser || !c.IsInternalOnly).OrderBy(c => c.CreatedAt).Select(c => new TicketCommentResponse
            {
                Id = c.Id, TicketId = c.TicketId, Author = c.AuthorUser == null ? "System" : c.AuthorUser.FirstName + " " + c.AuthorUser.LastName,
                Role = c.AuthorUser == null ? "System" : c.AuthorUser.Role.ToString(), CommentType = c.CommentType.ToString(),
                Text = c.CommentText, IsInternal = c.IsInternalOnly, Time = c.CreatedAt
            }).ToList()
        });
    }

    public async Task<ServiceResult<TicketCreatedResponse>> CreateAsync(TicketCreateRequest x)
    {
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        if (actor.Role is UserRole.Technician) return ServiceError.Forbidden();
        var site = await uow.SiteLocations.FirstOrDefaultAsync(s => s.Id == x.SiteLocationId && s.IsActive);
        if (site is null || site.CanonicalCustomerId != x.CanonicalCustomerId) return ServiceError.BadRequest("Select an active site that belongs to the selected customer.");
        var asset = await uow.AssetEquipment.FirstOrDefaultAsync(a => a.Id == x.AssetEquipmentId && a.SiteLocationId == site.Id && a.Status == AssetStatus.Active);
        if (asset is null) return ServiceError.BadRequest("Select an active asset registered at the selected site.");
        var titleCheck = InputValidator.ValidateRequiredText(x.Title, "Issue title", 3, 200);
        var descCheck = InputValidator.ValidateRequiredText(x.Description, "Description", 5, 2000);
        if (!titleCheck.isValid || !descCheck.isValid) return ServiceError.Validation(new Dictionary<string, string[]>
        {
            ["title"] = titleCheck.isValid ? [] : [titleCheck.errorMessage],
            ["description"] = descCheck.isValid ? [] : [descCheck.errorMessage]
        });
        if (actor.Role == UserRole.EndUser && actor.CustomerId != site.CanonicalCustomerId) return ServiceError.Forbidden();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        if (actor.Role == UserRole.VendorAdmin && !await uow.SiteLocations.AnyAsync(s => s.Id == site.Id && s.PrimaryVendorId == actor.VendorId)) return ServiceError.Forbidden();

        var (responseWindow, resolutionWindow) = SlaCalculator.GetDefaultDurations(x.Priority);
        var now = DateTime.UtcNow;
        await using var transaction = await uow.BeginTransactionAsync();
        var ticket = new ServiceTicket
        {
            TicketNumber = $"TKT-{Guid.NewGuid():N}"[..12].ToUpperInvariant(), CanonicalCustomerId = site.CanonicalCustomerId,
            SiteLocationId = site.Id, AssetEquipmentId = asset.Id, VendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId : null,
            Title = x.Title.Trim(), Description = x.Description!.Trim(), Priority = x.Priority, Status = TicketStatus.Open,
            RaisedByUserId = actor.Id, TargetResponseAt = now.Add(responseWindow), TargetResolutionAt = now.Add(resolutionWindow), SLAState = SLAState.WithinSLA
        };
        uow.ServiceTickets.Add(ticket);
        await uow.SaveChangesAsync();
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = ticket.Id, AuthorUserId = actor.Id, CommentType = CommentType.StatusChange,
            CommentText = $"Ticket raised by {actor.FirstName} {actor.LastName} ({actor.Role})."
        });
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult<TicketCreatedResponse>.Created($"/api/tickets/{ticket.Id}", new TicketCreatedResponse
        {
            Id = ticket.Id, TicketNumber = ticket.TicketNumber, Status = ticket.Status, Priority = ticket.Priority,
            CanonicalCustomerId = ticket.CanonicalCustomerId, SiteLocationId = ticket.SiteLocationId, AssetEquipmentId = ticket.AssetEquipmentId,
            VendorId = ticket.VendorId, TargetResponseAt = ticket.TargetResponseAt, TargetResolutionAt = ticket.TargetResolutionAt
        });
    }

    public async Task<ServiceResult<object>> UpdateAsync(int id, TicketUpdateRequest x)
    {
        if (x.Status.HasValue)
        {
            var statusResult = await UpdateStatusAsync(id, new TicketStatusRequest(
                x.ActingUserId, x.Status.Value, x.ResolutionNotes, x.ResolutionReviewed, x.AdminOverrideReason));
            return statusResult.Succeeded ? ServiceResult<object>.Ok(statusResult.Value!) : statusResult.Error!;
        }
        if (x.AssignedTechnicianId.HasValue) return ServiceError.BadRequest("Use POST /api/tickets/{id}/assign to apply console assignment rules.");
        var actor = await uow.Users.GetActiveAsync(x.ActingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        var t = await uow.ServiceTickets.FindAsync(id);
        if (t is null) return ServiceError.NotFound();
        if (!CanEdit(actor, t, allowTechnician: false)) return ServiceError.Forbidden();
        if (x.Priority.HasValue) t.Priority = x.Priority.Value;
        t.UpdatedAt = DateTime.UtcNow;
        await uow.SaveChangesAsync();
        return ServiceResult<object>.Ok(t.ToTicketResponse());
    }

    public async Task<ServiceResult<TicketClaimResponse>> ClaimAsync(int id, TicketClaimRequest input)
    {
        var actor = await uow.Users.FirstOrDefaultAsync(u => u.Id == input.CoordinatorId && u.IsActive &&
            (u.Role == UserRole.ServiceCoordinator || u.Role == UserRole.SuperAdmin));
        if (actor is null) return ServiceError.BadRequest("An active service coordinator or super admin is required.");
        if (!await uow.ServiceTickets.AnyAsync(t => t.Id == id)) return ServiceError.NotFound();
        var now = DateTime.UtcNow;
        await using var transaction = await uow.BeginTransactionAsync();
        // Conditional update: only one coordinator can win the claim.
        var affected = await uow.ServiceTickets.Where(t => t.Id == id && t.OwnerCoordinatorId == null && t.Status != TicketStatus.Closed)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.OwnerCoordinatorId, actor.Id)
                .SetProperty(t => t.ClaimedAt, now).SetProperty(t => t.UpdatedAt, now));
        if (affected == 0) return ServiceError.Conflict("Ticket is already claimed or closed.");
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
            CommentText = $"Ticket claimed by coordinator {actor.FirstName} {actor.LastName}."
        });
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult<TicketClaimResponse>.Ok(new TicketClaimResponse(id, actor.Id, now));
    }

    public async Task<ServiceResult<TicketClaimResponse>> TakeoverAsync(int id, TicketTakeoverRequest input)
    {
        var reason = input.Reason?.Trim() ?? "";
        if (reason.Length < 5 || reason.Length > 500) return ServiceError.Validation("reason", "Takeover reason must be between 5 and 500 characters.");
        var actor = await uow.Users.FirstOrDefaultAsync(u => u.Id == input.CoordinatorId && u.IsActive && u.Role == UserRole.ServiceCoordinator);
        if (actor is null) return ServiceError.BadRequest("An active service coordinator is required.");
        var ticket = await uow.ServiceTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return ServiceError.NotFound();
        if (ticket.Status == TicketStatus.Closed) return ServiceError.Conflict("Closed tickets cannot be taken over.");
        if (!ticket.OwnerCoordinatorId.HasValue) return ServiceError.Conflict("Unclaimed tickets must be claimed from the dispatch queue.");
        if (ticket.OwnerCoordinatorId == actor.Id) return ServiceError.Conflict("You already own this ticket.");
        var previousOwner = await uow.Users.Where(u => u.Id == ticket.OwnerCoordinatorId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync();
        var now = DateTime.UtcNow;
        await using var transaction = await uow.BeginTransactionAsync();
        var affected = await uow.ServiceTickets.Where(t => t.Id == id && t.OwnerCoordinatorId == ticket.OwnerCoordinatorId && t.Status != TicketStatus.Closed)
            .ExecuteUpdateAsync(update => update.SetProperty(t => t.OwnerCoordinatorId, actor.Id)
                .SetProperty(t => t.ClaimedAt, now).SetProperty(t => t.UpdatedAt, now));
        if (affected == 0) return ServiceError.Conflict("Ticket ownership changed; reload and try again.");
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
            CommentText = $"Ticket taken over from {previousOwner ?? "unassigned queue"} by {actor.FirstName} {actor.LastName}. Reason: {reason}"
        });
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult<TicketClaimResponse>.Ok(new TicketClaimResponse(id, actor.Id, now));
    }

    public async Task<ServiceResult<TicketAssignmentResponse>> AssignAsync(int id, TicketAssignRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor is null) return ServiceError.Forbidden();
        var ticket = await uow.ServiceTickets.Include(t => t.Asset).FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return ServiceError.NotFound();
        var ticketAuthorization = TicketAssignmentPolicy.AuthorizeTicket(actor, ticket);
        if (!ticketAuthorization.IsAllowed) return AssignmentError(ticketAuthorization);
        var tech = await uow.Users.Include(u => u.Vendor)
            .FirstOrDefaultAsync(u => u.Id == input.TechnicianId && u.Role == UserRole.Technician);
        if (tech is null) return ServiceError.BadRequest("Select an active technician.");
        var technicianAuthorization = TicketAssignmentPolicy.AuthorizeTechnician(actor, ticket, tech);
        if (!technicianAuthorization.IsAllowed) return AssignmentError(technicianAuthorization);
        if (ticket.AssignedTechnicianId == tech.Id) return ServiceError.Conflict($"{tech.FirstName} {tech.LastName} is already assigned to this ticket.");

        var oldTechId = ticket.AssignedTechnicianId;
        var now = DateTime.UtcNow;
        await using var tx = await uow.BeginTransactionAsync();
        var shouldClaim = actor.Role == UserRole.ServiceCoordinator && ticket.OwnerCoordinatorId is null;
        var assignmentQuery = uow.ServiceTickets.Where(t => t.Id == id &&
            (t.Status == TicketStatus.Open || t.Status == TicketStatus.Assigned));
        if (actor.Role == UserRole.VendorAdmin) assignmentQuery = assignmentQuery.Where(t => t.VendorId == actor.VendorId);
        if (actor.Role == UserRole.ServiceCoordinator)
            assignmentQuery = assignmentQuery.Where(t => shouldClaim ? t.OwnerCoordinatorId == null : t.OwnerCoordinatorId == actor.Id);
        var assigned = await assignmentQuery.ExecuteUpdateAsync(update => update
            .SetProperty(t => t.AssignedTechnicianId, tech.Id)
            .SetProperty(t => t.VendorId, tech.VendorId)
            .SetProperty(t => t.AssignedByUserId, actor.Id)
            .SetProperty(t => t.AssignedAt, now)
            .SetProperty(t => t.Status, t => t.Status == TicketStatus.Open ? TicketStatus.Assigned : t.Status)
            .SetProperty(t => t.RespondedAt, t => t.RespondedAt ?? now)
            .SetProperty(t => t.OwnerCoordinatorId, t => shouldClaim ? actor.Id : t.OwnerCoordinatorId)
            .SetProperty(t => t.ClaimedAt, t => shouldClaim ? now : t.ClaimedAt)
            .SetProperty(t => t.UpdatedAt, now));
        if (assigned == 0)
            return ServiceError.Conflict("Ticket status or ownership changed; reload and try again.");

        // First job for this vendor at this customer: create the vendor's account for the customer on the fly.
        if (tech.VendorId is int vendorId && !await uow.BrandCustomerAccounts.AnyAsync(a => a.CanonicalCustomerId == ticket.CanonicalCustomerId && a.VendorId == vendorId))
        {
            var customer = await uow.CanonicalCustomers.FindAsync(ticket.CanonicalCustomerId);
            if (customer is null) return ServiceError.Conflict("Ticket customer was not found.");
            var localAccount = $"SELF-{customer.CanonicalCode}";
            if (await uow.BrandCustomerAccounts.AnyAsync(a => a.VendorId == vendorId && a.LocalAccountNumber == localAccount)) localAccount = $"SELF-{Guid.NewGuid():N}";
            uow.BrandCustomerAccounts.Add(new BrandCustomerAccount
            {
                CanonicalCustomerId = customer.Id, VendorId = vendorId, LocalAccountNumber = localAccount, LocalCustomerName = customer.CustomerName,
                ContactEmail = customer.PrimaryContactEmail, ContactPhone = customer.PrimaryContactPhone, BillingAddress = customer.BillingAddress,
                AccountStatus = "Active", SourceSystem = "FirstTicketAssignment"
            });
        }
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
            CommentText = $"{(shouldClaim ? "Ticket claimed and " : "")}Assigned to {tech.FirstName} {tech.LastName} ({tech.Vendor?.BrandName ?? "Independent"}) by {actor.FirstName} {actor.LastName}."
        });
        await uow.SaveChangesAsync();
        if (oldTechId.HasValue && oldTechId != tech.Id) await availability.RefreshAsync(oldTechId.Value);
        await availability.RefreshAsync(tech.Id);
        await tx.CommitAsync();
        return ServiceResult<TicketAssignmentResponse>.Ok(new TicketAssignmentResponse
        {
            Id = ticket.Id, TicketNumber = ticket.TicketNumber, Status = ticket.Status == TicketStatus.Open ? TicketStatus.Assigned : ticket.Status, VendorId = tech.VendorId,
            AssignedTechnicianId = tech.Id, AssignedByUserId = actor.Id, AssignedAt = now
        });
    }

    public async Task<ServiceResult<TicketStatusResponse>> UpdateStatusAsync(int id, TicketStatusRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor is null) return ServiceError.Forbidden();
        var ticket = await uow.ServiceTickets.FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return ServiceError.NotFound();
        if (!CanEdit(actor, ticket, allowTechnician: true)) return ServiceError.Forbidden();
        var next = input.Status;
        var allowed = actor.Role switch
        {
            UserRole.Technician => next is TicketStatus.InProgress or TicketStatus.Resolved,
            UserRole.ServiceCoordinator or UserRole.SuperAdmin => next is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.Resolved or TicketStatus.Closed,
            UserRole.VendorAdmin => next is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.Resolved,
            _ => false
        };
        if (!allowed) return ServiceError.BadRequest("This role cannot set the requested ticket status.");
        if (ticket.Status == TicketStatus.Closed || (int)next < (int)ticket.Status || (int)next > (int)ticket.Status + 1)
            return ServiceError.Conflict("Ticket status must follow the forward lifecycle one step at a time. Use the reopen action for closed tickets.");
        if (next == TicketStatus.Closed && actor.Role is not (UserRole.ServiceCoordinator or UserRole.SuperAdmin)) return ServiceError.Forbidden();
        var notes = input.ResolutionNotes?.Trim();
        if (next == TicketStatus.Resolved && (string.IsNullOrWhiteSpace(notes) || notes.Length < 5 || notes.Length > 5000))
            return ServiceError.Validation("resolutionNotes", "Resolution notes must be 5–5000 characters.");

        var previousTech = ticket.AssignedTechnicianId;
        var previousStatus = ticket.Status;
        var now = DateTime.UtcNow;

        string? adminOverrideReason = null;
        if (next == TicketStatus.Closed)
        {
            if (ticket.Status != TicketStatus.Resolved)
                return ServiceError.Conflict("Only Resolved tickets can be closed.");
            if (string.IsNullOrWhiteSpace(ticket.ResolutionNotes))
                return ServiceError.Conflict("Resolution notes must be recorded before this ticket can be closed.");
            if (!input.ResolutionReviewed)
                return ServiceError.Validation("resolutionReviewed", "Confirm that you reviewed the resolution notes before closing.");

            if (actor.Role == UserRole.ServiceCoordinator && ticket.OwnerCoordinatorId != actor.Id)
                return ServiceError.Forbidden("Only the ticket's owning coordinator may close it.");
            if (actor.Role == UserRole.SuperAdmin)
            {
                adminOverrideReason = input.AdminOverrideReason?.Trim();
                if (string.IsNullOrWhiteSpace(adminOverrideReason) || adminOverrideReason.Length is < 5 or > 500)
                    return ServiceError.Validation("adminOverrideReason", "An administrative closure reason of 5–500 characters is required.");
            }
        }

        ticket.Status = next; ticket.UpdatedAt = now;
        if (next == TicketStatus.Resolved)
        {
            ticket.ResolvedAt = now; ticket.ResolutionNotes = notes;
            if (ticket.TargetResolutionAt.HasValue) ticket.SLAState = SlaCalculator.ComputeState(ticket.CreatedAt, ticket.TargetResolutionAt.Value, now, now);
        }
        if (next == TicketStatus.Closed) ticket.ClosedAt = now;
        if (next == TicketStatus.InProgress) ticket.RespondedAt ??= now;
        if (!string.IsNullOrWhiteSpace(input.ResolutionNotes) && next is not (TicketStatus.Resolved or TicketStatus.Closed))
            ticket.ResolutionNotes = notes;
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = id, AuthorUserId = actor.Id,
            CommentType = next == TicketStatus.Resolved ? CommentType.Resolution : CommentType.StatusChange,
            CommentText = next switch
            {
                TicketStatus.Resolved => $"Ticket resolved. {notes}",
                TicketStatus.Closed when actor.Role == UserRole.SuperAdmin =>
                    $"Ticket closed by Super Admin {actor.FirstName} {actor.LastName}. Resolution notes reviewed. Override reason: {adminOverrideReason}",
                TicketStatus.Closed =>
                    $"Ticket closed by owning coordinator {actor.FirstName} {actor.LastName}. Resolution notes reviewed.",
                _ => $"Status changed from {previousStatus} to {next} by {actor.FirstName} {actor.LastName}."
            },
            IsInternalOnly = next == TicketStatus.Closed && actor.Role == UserRole.SuperAdmin
        });
        await uow.SaveChangesAsync();
        if (previousTech.HasValue) await availability.RefreshAsync(previousTech.Value);
        return ServiceResult<TicketStatusResponse>.Ok(new TicketStatusResponse
        {
            Id = ticket.Id, Status = ticket.Status, ResolutionNotes = ticket.ResolutionNotes, ResolvedAt = ticket.ResolvedAt,
            ClosedAt = ticket.ClosedAt, SLAState = ticket.SLAState
        });
    }

    public async Task<ServiceResult<TicketReopenResponse>> ReopenAsync(int id, ActingUserRequest input)
    {
        var actor = await uow.Users.GetActiveAsync(input.ActingUserId);
        if (actor?.Role != UserRole.EndUser) return ServiceError.Forbidden();
        var ticket = await uow.ServiceTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return ServiceError.NotFound();
        if (ticket.CanonicalCustomerId != actor.CustomerId) return ServiceError.Forbidden();
        if (ticket.Status != TicketStatus.Closed) return ServiceError.Conflict("Only closed tickets can be reopened.");
        var nextStatus = ticket.AssignedTechnicianId.HasValue ? TicketStatus.Assigned : TicketStatus.Open;
        var now = DateTime.UtcNow;
        await using var transaction = await uow.BeginTransactionAsync();
        var changed = await uow.ServiceTickets.Where(t => t.Id == id && t.Status == TicketStatus.Closed)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.Status, nextStatus).SetProperty(t => t.ClosedAt, (DateTime?)null)
                .SetProperty(t => t.ResolvedAt, (DateTime?)null).SetProperty(t => t.ResolutionNotes, (string?)null)
                .SetProperty(t => t.UpdatedAt, now));
        if (changed == 0) return ServiceError.Conflict("Ticket status changed; refresh before reopening.");
        uow.TicketComments.Add(new TicketComment
        {
            TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.StatusChange,
            CommentText = $"Ticket reopened by customer {actor.FirstName} {actor.LastName}."
        });
        if (ticket.AssignedTechnicianId is int techId) await availability.RefreshAsync(techId);
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        return ServiceResult<TicketReopenResponse>.Ok(new TicketReopenResponse(id, nextStatus.ToString()));
    }

    public async Task<ServiceResult<IReadOnlyList<TechnicianSuggestionResponse>>> SuggestTechniciansAsync(int id, int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null || actor.Role is not (UserRole.ServiceCoordinator or UserRole.VendorAdmin or UserRole.SuperAdmin)) return ServiceError.Forbidden();
        var ticket = await uow.ServiceTickets.Include(t => t.Asset).FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return ServiceError.NotFound();
        var authorization = TicketAssignmentPolicy.AuthorizeTicket(actor, ticket);
        if (!authorization.IsAllowed) return AssignmentError(authorization);
        var techQuery = uow.Users.Include(u => u.Vendor).Where(u =>
            u.Role == UserRole.Technician && u.IsActive &&
            u.AvailabilityStatus != TechnicianAvailability.OffDuty &&
            u.Vendor != null && u.Vendor.IsActive && u.Vendor.Status == VendorStatus.Active);
        if (actor.Role == UserRole.VendorAdmin) techQuery = techQuery.Where(u => u.VendorId == actor.VendorId);
        var techs = await techQuery.ToListAsync();
        var ids = techs.Select(t => t.Id).ToArray();
        var workloads = await uow.ServiceTickets.Where(t => t.AssignedTechnicianId.HasValue && ids.Contains(t.AssignedTechnicianId.Value)
                && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved)
            .GroupBy(t => t.AssignedTechnicianId!.Value).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Count);
        foreach (var tech in techs) await availability.RefreshAsync(tech.Id);
        var category = ticket.Asset?.Category.ToString() ?? "";
        // Best specialisation match first, then the lightest workload, then name.
        var ranked = techs.Select(t => new { Tech = t, Match = SpecialisationMatches(t.Specialisation, category), Workload = workloads.GetValueOrDefault(t.Id) })
            .OrderByDescending(x => x.Match).ThenBy(x => x.Workload).ThenBy(x => x.Tech.LastName).ThenBy(x => x.Tech.FirstName)
            .Select(x => new TechnicianSuggestionResponse
            {
                Id = x.Tech.Id, FirstName = x.Tech.FirstName, LastName = x.Tech.LastName, Email = x.Tech.Email, PhoneNumber = x.Tech.PhoneNumber,
                VendorId = x.Tech.VendorId, VendorName = x.Tech.Vendor?.BrandName, Specialisation = x.Tech.Specialisation,
                IsSpecialisationMatch = x.Match, ActiveJobs = x.Workload, Availability = x.Tech.AvailabilityStatus.ToString()
            }).ToList();
        return ServiceResult<IReadOnlyList<TechnicianSuggestionResponse>>.Ok(ranked);
    }

    /// <summary>Who may change a ticket: Super Admin; the ticket's vendor admin; its owning (or any, if unclaimed) coordinator; optionally its technician.</summary>
    private static ServiceError AssignmentError(TicketAssignmentAuthorization authorization) =>
        authorization.Failure switch
        {
            TicketAssignmentFailure.Forbidden => ServiceError.Forbidden(authorization.ErrorMessage),
            TicketAssignmentFailure.Conflict => ServiceError.Conflict(authorization.ErrorMessage),
            TicketAssignmentFailure.BadRequest => ServiceError.BadRequest(authorization.ErrorMessage),
            _ => throw new ArgumentOutOfRangeException(nameof(authorization), authorization.Failure, "Unknown assignment authorization failure.")
        };

    private static bool CanEdit(User actor, ServiceTicket t, bool allowTechnician) =>
        actor.Role == UserRole.SuperAdmin ||
        allowTechnician && actor.Role == UserRole.Technician && t.AssignedTechnicianId == actor.Id ||
        actor.Role == UserRole.VendorAdmin && actor.VendorId.HasValue && t.VendorId == actor.VendorId.Value ||
        actor.Role == UserRole.ServiceCoordinator && (t.OwnerCoordinatorId == actor.Id || t.OwnerCoordinatorId == null);

    private static bool SpecialisationMatches(string? specialisation, string category) => !string.IsNullOrWhiteSpace(specialisation) &&
        (specialisation.Contains(category, StringComparison.OrdinalIgnoreCase) ||
         category == "RooftopUnit" && specialisation.Contains("HVAC", StringComparison.OrdinalIgnoreCase) ||
         category == "Chiller" && specialisation.Contains("Chiller", StringComparison.OrdinalIgnoreCase) ||
         category.Contains("Cooler", StringComparison.OrdinalIgnoreCase) && specialisation.Contains("Refrigeration", StringComparison.OrdinalIgnoreCase) ||
         category.Contains("Rack", StringComparison.OrdinalIgnoreCase) && specialisation.Contains("Refrigeration", StringComparison.OrdinalIgnoreCase));

    private static string? FullName(User? user) => user is null ? null : $"{user.FirstName} {user.LastName}";
}
