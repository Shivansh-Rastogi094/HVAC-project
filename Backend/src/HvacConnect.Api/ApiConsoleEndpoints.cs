using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

internal static class ApiConsoleEndpoints
{
    private static readonly HashSet<string> AutomaticMilestones = new(StringComparer.OrdinalIgnoreCase)
        { "vendor_profile", "imports_staged", "duplicates_resolved", "registry_committed", "quality_95" };

    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/api/tickets/{id:int}/reopen", ReopenTicket);
        app.MapGet("/api/tickets/{id:int}/technician-suggestions", TechnicianSuggestions);
        app.MapGet("/api/technicians/{id:int}/schedule", TechnicianSchedule);
        app.MapPost("/api/vendors/{id:int}/admins", CreateVendorAdmin);
        app.MapPost("/api/vendors/{id:int}/onboarding", AddChecklistItem);
        app.MapDelete("/api/onboarding/{id:int}", DeleteChecklistItem);
        app.MapPost("/api/vendors/{id:int}/onboarding/approve-phase1", ApprovePhase1);
        app.MapPost("/api/vendors/{id:int}/onboarding/complete", CompleteOnboarding);
        app.MapPost("/api/tickets/{id:int}/assign", AssignTicket);
        app.MapPost("/api/tickets/{id:int}/status", UpdateTicketStatus);
    }

    private static async Task<IResult> ReopenTicket(int id, ActingUserInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor?.Role != UserRole.EndUser) return ApiResults.Forbidden();
        var ticket = await db.ServiceTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return Results.NotFound();
        if (ticket.CanonicalCustomerId != actor.CustomerId) return ApiResults.Forbidden();
        if (ticket.Status != TicketStatus.Closed) return Results.Conflict(new { message = "Only closed tickets can be reopened." });
        var nextStatus = ticket.AssignedTechnicianId.HasValue ? TicketStatus.Assigned : TicketStatus.Open;
        var now = DateTime.UtcNow;
        await using var transaction = await db.Database.BeginTransactionAsync();
        var changed = await db.ServiceTickets.Where(t => t.Id == id && t.Status == TicketStatus.Closed)
            .ExecuteUpdateAsync(set => set.SetProperty(t => t.Status, nextStatus).SetProperty(t => t.ClosedAt, (DateTime?)null)
                .SetProperty(t => t.ResolvedAt, (DateTime?)null).SetProperty(t => t.UpdatedAt, now));
        if (changed == 0) return Results.Conflict(new { message = "Ticket status changed; refresh before reopening." });
        db.TicketComments.Add(new TicketComment { TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.StatusChange,
            CommentText = $"Ticket reopened by customer {actor.FirstName} {actor.LastName}." });
        if (ticket.AssignedTechnicianId is int techId) await RefreshAvailability(db, techId);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        return Results.Ok(new { ticketId = id, status = nextStatus.ToString() });
    }

    private static async Task<IResult> TechnicianSuggestions(int id, int actingUserId, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);
        if (actor is null || actor.Role is not (UserRole.ServiceCoordinator or UserRole.VendorAdmin or UserRole.SuperAdmin)) return ApiResults.Forbidden();
        var ticket = await db.ServiceTickets.Include(t => t.Asset).FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return Results.NotFound();
        if (actor.Role == UserRole.VendorAdmin && ticket.VendorId != actor.VendorId) return ApiResults.Forbidden();
        var techQuery = db.Users.Include(u => u.Vendor).Where(u => u.Role == UserRole.Technician && u.IsActive);
        if (actor.Role == UserRole.VendorAdmin) techQuery = techQuery.Where(u => u.VendorId == actor.VendorId);
        var techs = await techQuery.ToListAsync();
        var ids = techs.Select(t => t.Id).ToArray();
        var workloads = await db.ServiceTickets.Where(t => t.AssignedTechnicianId.HasValue && ids.Contains(t.AssignedTechnicianId.Value)
                && t.Status != TicketStatus.Closed && t.Status != TicketStatus.Resolved)
            .GroupBy(t => t.AssignedTechnicianId!.Value).Select(g => new { Id = g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Id, x => x.Count);
        foreach (var tech in techs) await RefreshAvailability(db, tech.Id);
        var category = ticket.Asset?.Category.ToString() ?? "";
        var ranked = techs.Select(t => new { Tech = t, Match = Matches(t.Specialisation, category), Workload = workloads.GetValueOrDefault(t.Id) })
            .OrderByDescending(x => x.Match).ThenBy(x => x.Workload).ThenBy(x => x.Tech.LastName).ThenBy(x => x.Tech.FirstName)
            .Select(x => new { x.Tech.Id, x.Tech.FirstName, x.Tech.LastName, x.Tech.Email, x.Tech.PhoneNumber, x.Tech.VendorId,
                vendorName = x.Tech.Vendor?.BrandName, specialisation = x.Tech.Specialisation, isSpecialisationMatch = x.Match,
                activeJobs = x.Workload, availability = x.Tech.AvailabilityStatus.ToString() }).ToList();
        return Results.Ok(ranked);
    }

    private static bool Matches(string? specialisation, string category) => !string.IsNullOrWhiteSpace(specialisation) &&
        (specialisation.Contains(category, StringComparison.OrdinalIgnoreCase) ||
         category == "RooftopUnit" && specialisation.Contains("HVAC", StringComparison.OrdinalIgnoreCase) ||
         category == "Chiller" && specialisation.Contains("Chiller", StringComparison.OrdinalIgnoreCase) ||
         category.Contains("Cooler", StringComparison.OrdinalIgnoreCase) && specialisation.Contains("Refrigeration", StringComparison.OrdinalIgnoreCase) ||
         category.Contains("Rack", StringComparison.OrdinalIgnoreCase) && specialisation.Contains("Refrigeration", StringComparison.OrdinalIgnoreCase));

    private static async Task<IResult> TechnicianSchedule(int id, int actingUserId, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);
        var tech = await db.Users.Include(u => u.Vendor).FirstOrDefaultAsync(u => u.Id == id && u.Role == UserRole.Technician);
        if (actor is null || tech is null) return Results.NotFound();
        var authorized = actor.Role switch
        {
            UserRole.Technician => actor.Id == tech.Id,
            UserRole.SuperAdmin or UserRole.ServiceCoordinator => true,
            UserRole.VendorAdmin => actor.VendorId == tech.VendorId,
            _ => false
        };
        if (!authorized) return ApiResults.Forbidden();
        await RefreshAvailability(db, id);
        var jobs = await db.ServiceTickets.Where(t => t.AssignedTechnicianId == id && t.Status != TicketStatus.Closed)
            .Include(t => t.Customer).Include(t => t.SiteLocation).Include(t => t.Asset)
            .OrderBy(t => t.TargetResolutionAt).Select(t => new { t.Id, t.TicketNumber, t.Title, t.Status, t.Priority,
                t.TargetResponseAt, t.TargetResolutionAt, t.CreatedAt, t.ResolvedAt, customerName = t.Customer!.CustomerName,
                locationName = t.SiteLocation!.SiteName, assetTag = t.Asset!.AssetTag, slaState = t.TargetResolutionAt.HasValue
                    ? SlaCalculator.ComputeState(t.CreatedAt, t.TargetResolutionAt.Value, t.ResolvedAt, DateTime.UtcNow) : SLAState.WithinSLA }).ToListAsync();
        return Results.Ok(new { technician = new { tech.Id, tech.EmployeeCode, tech.FirstName, tech.LastName, tech.Email,
            tech.PhoneNumber, tech.VendorId, vendorName = tech.Vendor?.BrandName, specialisation = tech.Specialisation,
            availability = tech.AvailabilityStatus.ToString(), tech.IsActive }, activeJobs = jobs.Count, jobs });
    }

    private static async Task<IResult> CreateVendorAdmin(int id, VendorAdminCreateInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
        var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == id && v.IsActive);
        if (vendor is null) return Results.BadRequest(new { message = "Select an active vendor." });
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
        if (errors.Count > 0) return Results.ValidationProblem(errors);
        if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
        var user = new User { FirstName = input.FirstName!.Trim(), LastName = input.LastName!.Trim(), Email = email,
            PasswordHash = PasswordService.HashPassword(input.Password!), Role = UserRole.VendorAdmin, VendorId = id, IsActive = true };
        db.Users.Add(user); await db.SaveChangesAsync();
        return Results.Created($"/api/auth/me/{user.Id}", StaffViewDto(user, vendor.BrandName, vendor.VendorCode));
    }

    private static async Task<IResult> AddChecklistItem(int id, ChecklistCreateInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
        var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == id);
        if (vendor is null) return Results.NotFound();
        var phase = NormalizePhase(input.Phase);
        var description = InputValidator.ValidateRequiredText(input.TaskDescription, "Milestone description", 5, 250);
        if (phase is null) return Results.ValidationProblem(new Dictionary<string, string[]> { ["phase"] = ["Phase must be 1 or 2."] });
        if (!description.isValid) return Results.ValidationProblem(new Dictionary<string, string[]> { ["taskDescription"] = [description.errorMessage] });
        if (IsPhaseLocked(vendor, phase)) return Results.Conflict(new { message = $"{phase} is approved or the vendor is fully unified." });
        var order = (await db.VendorOnboardingChecklists.Where(c => c.VendorId == id && c.Phase == phase).MaxAsync(c => (int?)c.SortOrder) ?? 0) + 1;
        var item = new VendorOnboardingChecklist { VendorId = id, Phase = phase, TaskDescription = input.TaskDescription!.Trim(), SortOrder = order };
        db.VendorOnboardingChecklists.Add(item); await db.SaveChangesAsync();
        return Results.Created($"/api/onboarding/{item.Id}", item);
    }

    private static async Task<IResult> DeleteChecklistItem(int id, int actingUserId, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);
        if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
        var item = await db.VendorOnboardingChecklists.Include(c => c.Vendor).FirstOrDefaultAsync(c => c.Id == id);
        if (item is null) return Results.NotFound();
        if (item.Vendor is null || IsPhaseLocked(item.Vendor, item.Phase)) return Results.Conflict(new { message = "This onboarding phase is locked." });
        if (item.TaskCode is not null || item.IsCompleted) return Results.Conflict(new { message = "Only pending custom checklist items can be removed." });
        db.VendorOnboardingChecklists.Remove(item); await db.SaveChangesAsync();
        return Results.NoContent();
    }

    private static async Task<IResult> ApprovePhase1(int id, ActingUserInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
        var vendor = await db.Vendors.FindAsync(id);
        if (vendor is null) return Results.NotFound();
        if (vendor.Phase1ApprovedAt.HasValue) return Results.Conflict(new { message = "Phase 1 is already approved." });
        var items = await db.VendorOnboardingChecklists.Where(c => c.VendorId == id && c.Phase == "Phase 1").ToListAsync();
        if (items.Count == 0 || items.Any(c => !c.IsCompleted)) return Results.Conflict(new { message = "Complete every Phase 1 milestone before approval." });
        vendor.Phase1ApprovedAt = DateTime.UtcNow; vendor.Phase1ApprovedByUserId = actor.Id; vendor.OnboardingPhase = OnboardingPhase.Phase2_Planning;
        await db.SaveChangesAsync(); return Results.Ok(new { vendor.Id, vendor.OnboardingPhase, vendor.Phase1ApprovedAt, vendor.Phase1ApprovedByUserId });
    }

    private static async Task<IResult> CompleteOnboarding(int id, ActingUserInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
        var vendor = await db.Vendors.FindAsync(id);
        if (vendor is null) return Results.NotFound();
        if (!vendor.Phase1ApprovedAt.HasValue) return Results.Conflict(new { message = "Approve Phase 1 before finalizing the vendor." });
        if (vendor.OnboardingPhase == OnboardingPhase.Completed) return Results.Conflict(new { message = "Vendor onboarding is already complete." });
        var items = await db.VendorOnboardingChecklists.Where(c => c.VendorId == id && c.Phase == "Phase 2").ToListAsync();
        if (items.Count == 0 || items.Any(c => !c.IsCompleted)) return Results.Conflict(new { message = "Complete every Phase 2 milestone before finalizing." });
        vendor.OnboardingPhase = OnboardingPhase.Completed; vendor.Status = VendorStatus.Active; vendor.CompletedAt = DateTime.UtcNow; vendor.CompletedByUserId = actor.Id;
        await db.SaveChangesAsync(); return Results.Ok(vendor);
    }

    private static async Task<IResult> AssignTicket(int id, TicketAssignInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor is null || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator)) return ApiResults.Forbidden();
        var ticket = await db.ServiceTickets.Include(t => t.Asset).FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return Results.NotFound();
        if (ticket.Status == TicketStatus.Closed) return Results.Conflict(new { message = "Closed tickets cannot be assigned." });
        if (actor.Role == UserRole.VendorAdmin && ticket.VendorId != actor.VendorId && ticket.RaisedByUserId != actor.Id) return ApiResults.Forbidden();
        var tech = await db.Users.Include(u => u.Vendor).FirstOrDefaultAsync(u => u.Id == input.TechnicianId && u.Role == UserRole.Technician && u.IsActive);
        if (tech is null) return Results.BadRequest(new { message = "Select an active technician." });
        if (actor.Role == UserRole.VendorAdmin && tech.VendorId != actor.VendorId) return ApiResults.Forbidden();
        if (actor.Role == UserRole.ServiceCoordinator && ticket.OwnerCoordinatorId.HasValue && ticket.OwnerCoordinatorId != actor.Id) return Results.Conflict(new { message = "Only the ticket owner can assign this ticket." });
        var oldTechId = ticket.AssignedTechnicianId; var now = DateTime.UtcNow;
        await using var tx = await db.Database.BeginTransactionAsync();
        if (tech.VendorId is int vendorId && !await db.BrandCustomerAccounts.AnyAsync(a => a.CanonicalCustomerId == ticket.CanonicalCustomerId && a.VendorId == vendorId))
        {
            var customer = await db.CanonicalCustomers.FindAsync(ticket.CanonicalCustomerId);
            if (customer is null) return Results.Conflict(new { message = "Ticket customer was not found." });
            var localAccount = $"SELF-{customer.CanonicalCode}";
            if (await db.BrandCustomerAccounts.AnyAsync(a => a.VendorId == vendorId && a.LocalAccountNumber == localAccount)) localAccount = $"SELF-{Guid.NewGuid():N}";
            db.BrandCustomerAccounts.Add(new BrandCustomerAccount { CanonicalCustomerId = customer.Id, VendorId = vendorId,
                LocalAccountNumber = localAccount, LocalCustomerName = customer.CustomerName, ContactEmail = customer.PrimaryContactEmail,
                ContactPhone = customer.PrimaryContactPhone, BillingAddress = customer.BillingAddress, AccountStatus = "Active", SourceSystem = "FirstTicketAssignment" });
        }
        ticket.AssignedTechnicianId = tech.Id; ticket.VendorId = tech.VendorId; ticket.AssignedByUserId = actor.Id; ticket.AssignedAt = now;
        if (actor.Role == UserRole.ServiceCoordinator && ticket.OwnerCoordinatorId is null) { ticket.OwnerCoordinatorId = actor.Id; ticket.ClaimedAt = now; }
        if (ticket.Status == TicketStatus.Open) ticket.Status = TicketStatus.Assigned;
        ticket.RespondedAt ??= now; ticket.UpdatedAt = now;
        db.TicketComments.Add(new TicketComment { TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
            CommentText = $"Assigned to {tech.FirstName} {tech.LastName} ({tech.Vendor?.BrandName ?? "Independent"}) by {actor.FirstName} {actor.LastName}." });
        await db.SaveChangesAsync();
        if (oldTechId.HasValue && oldTechId != tech.Id) await RefreshAvailability(db, oldTechId.Value);
        await RefreshAvailability(db, tech.Id); await tx.CommitAsync();
        return Results.Ok(new { ticket.Id, ticket.TicketNumber, ticket.Status, ticket.VendorId, ticket.AssignedTechnicianId, ticket.AssignedByUserId, ticket.AssignedAt });
    }

    public static async Task<IResult> UpdateTicketStatus(int id, TicketStatusInput input, HvacDbContext db)
    {
        var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.ActingUserId && u.IsActive);
        if (actor is null) return ApiResults.Forbidden();
        var ticket = await db.ServiceTickets.FirstOrDefaultAsync(t => t.Id == id);
        if (ticket is null) return Results.NotFound();
        var canEdit = actor.Role == UserRole.SuperAdmin || actor.Role == UserRole.Technician && ticket.AssignedTechnicianId == actor.Id ||
            actor.Role == UserRole.VendorAdmin && (ticket.VendorId == actor.VendorId || ticket.VendorId == null) ||
            actor.Role == UserRole.ServiceCoordinator && (ticket.OwnerCoordinatorId == actor.Id || ticket.OwnerCoordinatorId == null);
        if (!canEdit) return ApiResults.Forbidden();
        var next = input.Status;
        var allowed = actor.Role switch
        {
            UserRole.Technician => next is TicketStatus.InProgress or TicketStatus.Resolved,
            UserRole.ServiceCoordinator or UserRole.SuperAdmin => next is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.Resolved or TicketStatus.Closed,
            UserRole.VendorAdmin => next is TicketStatus.Assigned or TicketStatus.InProgress or TicketStatus.Resolved,
            _ => false
        };
        if (!allowed) return Results.BadRequest(new { message = "This role cannot set the requested ticket status." });
        if (ticket.Status == TicketStatus.Closed || (int)next < (int)ticket.Status || (int)next > (int)ticket.Status + 1)
            return Results.Conflict(new { message = "Ticket status must follow the forward lifecycle one step at a time. Use the reopen action for closed tickets." });
        if (next == TicketStatus.Closed && actor.Role is not (UserRole.ServiceCoordinator or UserRole.SuperAdmin)) return ApiResults.Forbidden();
        var notes = input.ResolutionNotes?.Trim();
        if (next == TicketStatus.Resolved && (string.IsNullOrWhiteSpace(notes) || notes.Length < 5 || notes.Length > 5000)) return Results.ValidationProblem(new Dictionary<string, string[]> { ["resolutionNotes"] = ["Resolution notes must be 5–5000 characters."] });
        var previousTech = ticket.AssignedTechnicianId; var previousStatus = ticket.Status; var now = DateTime.UtcNow;
        ticket.Status = next; ticket.UpdatedAt = now;
        if (next == TicketStatus.Resolved) { ticket.ResolvedAt = now; ticket.ResolutionNotes = notes;
            if (ticket.TargetResolutionAt.HasValue) ticket.SLAState = SlaCalculator.ComputeState(ticket.CreatedAt, ticket.TargetResolutionAt.Value, now, now); }
        if (next == TicketStatus.Closed) ticket.ClosedAt = now;
        if (next == TicketStatus.InProgress) ticket.RespondedAt ??= now;
        if (!string.IsNullOrWhiteSpace(input.ResolutionNotes) && next != TicketStatus.Resolved) ticket.ResolutionNotes = notes;
        db.TicketComments.Add(new TicketComment { TicketId = id, AuthorUserId = actor.Id,
            CommentType = next == TicketStatus.Resolved ? CommentType.Resolution : CommentType.StatusChange,
            CommentText = next == TicketStatus.Resolved ? $"Ticket resolved. {notes}" : $"Status changed from {previousStatus} to {next} by {actor.FirstName} {actor.LastName}." });
        await db.SaveChangesAsync();
        if (previousTech.HasValue) await RefreshAvailability(db, previousTech.Value);
        return Results.Ok(new { ticket.Id, ticket.Status, ticket.ResolutionNotes, ticket.ResolvedAt, ticket.ClosedAt, ticket.SLAState });
    }

    private static async Task RefreshAvailability(HvacDbContext db, int techId)
    {
        var tech = await db.Users.FirstOrDefaultAsync(u => u.Id == techId && u.Role == UserRole.Technician);
        if (tech is null) return;
        var onJob = await db.ServiceTickets.AnyAsync(t => t.AssignedTechnicianId == techId &&
            (t.Status == TicketStatus.Assigned || t.Status == TicketStatus.InProgress));
        if (onJob) tech.AvailabilityStatus = TechnicianAvailability.OnJob;
        else if (tech.AvailabilityStatus == TechnicianAvailability.OnJob) tech.AvailabilityStatus = TechnicianAvailability.Available;
        await db.SaveChangesAsync();
    }

    private static string? NormalizePhase(string? phase) => phase?.Trim().ToLowerInvariant() switch
        { "1" or "phase 1" => "Phase 1", "2" or "phase 2" => "Phase 2", _ => null };
    private static bool IsPhaseLocked(Vendor vendor, string phase) => vendor.OnboardingPhase == OnboardingPhase.Completed || phase == "Phase 1" && vendor.Phase1ApprovedAt.HasValue;
    private static object StaffViewDto(User u, string? vendorName = null, string? vendorCode = null) => new
    {
        u.Id, u.EmployeeCode, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.Specialisation,
        role = u.Role.ToString(), u.VendorId, vendorCode = u.Vendor?.VendorCode ?? vendorCode,
        vendorName = u.Vendor?.BrandName ?? vendorName, u.IsActive, u.CreatedAt
    };
}

record ActingUserInput(int ActingUserId);
record VendorAdminCreateInput(int ActingUserId,string? FirstName,string? LastName,string? Email,string? Password);
record ChecklistCreateInput(int ActingUserId,string? Phase,string? TaskDescription);
record TicketAssignInput(int ActingUserId,int TechnicianId);
record TicketStatusInput(int ActingUserId,TicketStatus Status,string? ResolutionNotes);
