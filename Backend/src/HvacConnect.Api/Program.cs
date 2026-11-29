using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using HvacConnect.ConsoleApp;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=127.0.0.1;Port=5433;Database=hvac;Username=admin;Password=admin123";
builder.Services.AddDbContext<HvacDbContext>(o => o.UseNpgsql(connection,
    x => x.MigrationsHistoryTable("__EFMigrationsHistory", HvacDbContext.SchemaName)).UseSnakeCaseNamingConvention());
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
var app = builder.Build();
app.UseCors();
app.UseSwagger();
app.UseSwaggerUI(options =>
{
    options.SwaggerEndpoint("/swagger/v1/swagger.json", "HVAC Connect API v1");
    options.RoutePrefix = "swagger";
});
await using (var startupScope = app.Services.CreateAsyncScope())
{
    var db = startupScope.ServiceProvider.GetRequiredService<HvacDbContext>();
    await db.Database.MigrateAsync();
}
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "HvacConnect.Api" }));

app.MapPost("/api/auth/login", async (LoginRequest request, HvacDbContext db) => {
    if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password)) return Results.Unauthorized();
    var email = request.Email.Trim().ToLowerInvariant();
    var user = await db.Users.Include(x => x.Vendor).Include(x => x.Customer).SingleOrDefaultAsync(x => x.Email == email);
    if (user is null || !user.IsActive || !PasswordService.VerifyPassword(request.Password, user.PasswordHash)) return Results.Unauthorized();
    user.LastLoginAt = DateTime.UtcNow; await db.SaveChangesAsync();
    return Results.Ok(new { user = UserDto(user) });
});
app.MapPost("/api/auth/signup", async (SignupRequest request, HvacDbContext db) => {
    var name = request.Name?.Trim() ?? "";
    var email = request.Email?.Trim().ToLowerInvariant() ?? "";
    var pieces = name.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    if (pieces.Length == 0 || string.IsNullOrWhiteSpace(email) || !email.Contains('@') || string.IsNullOrEmpty(request.Password) || request.Password.Length < 8)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["Enter a name, valid email, and password with at least 8 characters."] });
    if (await db.Users.AnyAsync(x => x.Email == email))
        return Results.Conflict(new { message = "An account with this email already exists." });
    var customer = new CanonicalCustomer {
        CanonicalCode = $"SELF-{Guid.NewGuid():N}"[..13].ToUpperInvariant(), CustomerName = name,
        NormalizedName = name.ToUpperInvariant(), IsSelfRegistered = true, Status = CustomerStatus.Active
    };
    db.CanonicalCustomers.Add(customer);
    await db.SaveChangesAsync();
    var user = new User {
        FirstName = pieces[0], LastName = pieces.Length > 1 ? pieces[1] : "",
        Email = email, PasswordHash = PasswordService.HashPassword(request.Password),
        Role = UserRole.EndUser, IsActive = true, CustomerId = customer.Id
    };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    user.Customer = customer;
    return Results.Created($"/api/auth/me/{user.Id}", new { user = UserDto(user) });
});
app.MapGet("/api/auth/me/{id:int}", async (int id, HvacDbContext db) => { var u=await db.Users.Include(x=>x.Vendor).Include(x=>x.Customer).FirstOrDefaultAsync(x=>x.Id==id && x.IsActive); return u is null ? Results.NotFound() : Results.Ok(UserDto(u)); });

// Read endpoints return compact DTOs, avoiding EF navigation cycles and keeping the wire format stable.
app.MapGet("/api/vendors", async (HvacDbContext db) => Results.Ok(await db.Vendors.OrderBy(x=>x.BrandName).Select(x=>new { x.Id,x.VendorCode,x.BrandName,x.Region,x.Status,x.OnboardingPhase,x.PrimaryContactName,x.PrimaryContactEmail,x.PrimaryContactPhone,x.IsActive }).ToListAsync()));
app.MapPost("/api/vendors", async (VendorInput x,HvacDbContext db)=> { var v=new Vendor { VendorCode=x.VendorCode,BrandName=x.BrandName,Region=x.Region,LegalEntityName=x.LegalEntityName,PrimaryContactName=x.PrimaryContactName,PrimaryContactEmail=x.PrimaryContactEmail,PrimaryContactPhone=x.PrimaryContactPhone }; db.Vendors.Add(v); await db.SaveChangesAsync(); return Results.Created($"/api/vendors/{v.Id}",v); });
app.MapGet("/api/vendors/{id:int}", async (int id,HvacDbContext db)=> { var v=await db.Vendors.Include(x=>x.Checklists).FirstOrDefaultAsync(x=>x.Id==id); return v is null?Results.NotFound():Results.Ok(new {v.Id,v.VendorCode,v.BrandName,v.Region,v.Status,v.OnboardingPhase,v.Checklists}); });
app.MapPatch("/api/vendors/{id:int}",async(int id,VendorUpdate x,HvacDbContext db)=>{var v=await db.Vendors.FindAsync(id);if(v is null)return Results.NotFound();if(x.OnboardingPhase.HasValue)v.OnboardingPhase=x.OnboardingPhase.Value;if(x.Status.HasValue)v.Status=x.Status.Value;if(x.CutoverDate.HasValue)v.CutoverDate=x.CutoverDate;await db.SaveChangesAsync();return Results.Ok(v);});
app.MapGet("/api/customers", async (HvacDbContext db)=>Results.Ok(await db.CanonicalCustomers.OrderBy(x=>x.CustomerName).Select(x=>new {x.Id,x.CanonicalCode,x.CustomerName,x.CustomerType,x.PrimaryContactName,x.PrimaryContactEmail,x.PrimaryContactPhone,x.BillingAddress,x.Status}).ToListAsync()));
app.MapGet("/api/brand-accounts",async(HvacDbContext db)=>Results.Ok(await db.BrandCustomerAccounts.Include(x=>x.CanonicalCustomer).Include(x=>x.Vendor).Select(x=>new {x.Id,canonicalCustomerId=x.CanonicalCustomerId,canonicalCode=x.CanonicalCustomer!.CanonicalCode,x.VendorId,vendorCode=x.Vendor!.VendorCode,vendorName=x.Vendor.BrandName,x.LocalAccountNumber,x.AccountStatus}).ToListAsync()));
app.MapPost("/api/customers",async(CustomerInput x,HvacDbContext db)=>{var c=new CanonicalCustomer {CanonicalCode=x.CanonicalCode,CustomerName=x.CustomerName,NormalizedName=x.CustomerName.Trim().ToUpper(),CustomerType=x.CustomerType,PrimaryContactName=x.PrimaryContactName,PrimaryContactEmail=x.PrimaryContactEmail,PrimaryContactPhone=x.PrimaryContactPhone,BillingAddress=x.BillingAddress}; db.CanonicalCustomers.Add(c); await db.SaveChangesAsync(); return Results.Created($"/api/customers/{c.Id}",c);});
app.MapGet("/api/locations",async(HvacDbContext db)=>Results.Ok(await db.SiteLocations.Include(x=>x.Customer).Include(x=>x.PrimaryVendor).Select(x=>new {x.Id,x.SiteCode,x.SiteName,x.SiteType,x.CanonicalCustomerId,customerName=x.Customer!.CustomerName,x.PrimaryVendorId,vendorName=x.PrimaryVendor==null?null:x.PrimaryVendor.BrandName,x.AddressLine,x.City,x.State,x.PostalCode,x.TimeZone,x.OperatingHours,x.AccessInstructions,x.IsActive}).ToListAsync()));
app.MapPost("/api/locations",async(LocationInput x,HvacDbContext db)=>{var s=new SiteLocation {SiteCode=x.SiteCode,CanonicalCustomerId=x.CanonicalCustomerId,PrimaryVendorId=x.PrimaryVendorId,SiteName=x.SiteName,AddressLine=x.AddressLine,City=x.City,State=x.State,PostalCode=x.PostalCode,TimeZone=x.TimeZone ?? "America/New_York",OperatingHours=x.OperatingHours,SiteContactName=x.SiteContactName,SiteContactPhone=x.SiteContactPhone,AccessInstructions=x.AccessInstructions}; db.SiteLocations.Add(s); await db.SaveChangesAsync(); return Results.Created($"/api/locations/{s.Id}",s);});
app.MapGet("/api/assets",async(HvacDbContext db)=>Results.Ok(await db.AssetEquipment.Include(x=>x.SiteLocation).ThenInclude(x=>x!.Customer).Select(x=>new {x.Id,x.AssetTag,x.Category,x.Manufacturer,x.ModelNumber,x.SerialNumber,x.RefrigerantType,x.Status,x.SiteLocationId,locationName=x.SiteLocation!.SiteName,customerName=x.SiteLocation.Customer!.CustomerName,x.InstallDate,x.WarrantyEndDate}).ToListAsync()));
app.MapPost("/api/assets",async(AssetInput x,HvacDbContext db)=>{var a=new AssetEquipment {AssetTag=x.AssetTag,SiteLocationId=x.SiteLocationId,Category=x.Category,Manufacturer=x.Manufacturer,ModelNumber=x.ModelNumber,SerialNumber=x.SerialNumber,RefrigerantType=x.RefrigerantType,InstallDate=x.InstallDate,WarrantyEndDate=x.WarrantyEndDate,Status=x.Status ?? AssetStatus.Active}; db.AssetEquipment.Add(a); await db.SaveChangesAsync(); return Results.Created($"/api/assets/{a.Id}",a);});
app.MapGet("/api/tickets", async (int? ownerCoordinatorId, int? assignedTechnicianId, int? vendorId, bool? unclaimedOnly, TicketStatus? status, HvacDbContext db) => {
    var query = db.ServiceTickets.AsQueryable();
    if (ownerCoordinatorId.HasValue) query = query.Where(t => t.OwnerCoordinatorId == ownerCoordinatorId);
    if (assignedTechnicianId.HasValue) query = query.Where(t => t.AssignedTechnicianId == assignedTechnicianId);
    if (vendorId.HasValue) query = query.Where(t => t.VendorId == vendorId);
    if (unclaimedOnly == true) query = query.Where(t => t.OwnerCoordinatorId == null && t.Status != TicketStatus.Closed);
    if (status.HasValue) query = query.Where(t => t.Status == status);
    return Results.Ok(await query.Include(x=>x.Customer).Include(x=>x.SiteLocation).Include(x=>x.Asset).Include(x=>x.Vendor).Include(x=>x.AssignedTechnician).Include(x=>x.RaisedByUser).OrderByDescending(x=>x.CreatedAt).Select(x=>new {x.Id,x.TicketNumber,x.Title,x.Description,x.Priority,x.Status,x.SLAState,x.CanonicalCustomerId,customerName=x.Customer!.CustomerName,customerCode=x.Customer.CanonicalCode,x.SiteLocationId,siteCode=x.SiteLocation!.SiteCode,locationName=x.SiteLocation.SiteName,x.AssetEquipmentId,assetTag=x.Asset!.AssetTag,x.VendorId,vendorCode=x.Vendor==null?null:x.Vendor.VendorCode,vendorName=x.Vendor==null?null:x.Vendor.BrandName,x.RaisedByUserId,raisedBy=x.RaisedByUser==null?null:x.RaisedByUser.FirstName+" "+x.RaisedByUser.LastName,x.AssignedTechnicianId,technicianName=x.AssignedTechnician==null?null:x.AssignedTechnician.FirstName+" "+x.AssignedTechnician.LastName,x.OwnerCoordinatorId,ownerCoordinator=x.OwnerCoordinator==null?null:x.OwnerCoordinator.FirstName+" "+x.OwnerCoordinator.LastName,x.ClaimedAt,x.AssignedByUserId,x.AssignedAt,x.TargetResolutionAt,x.CreatedAt}).ToListAsync());
});
app.MapGet("/api/tickets/{id:int}",async(int id,HvacDbContext db)=>{var t=await db.ServiceTickets.Include(x=>x.Comments).ThenInclude(x=>x.AuthorUser).FirstOrDefaultAsync(x=>x.Id==id); return t is null?Results.NotFound():Results.Ok(new {t.Id,t.TicketNumber,t.Title,t.Description,t.Priority,t.Status,t.SLAState,t.ResolutionNotes,comments=t.Comments.OrderBy(c=>c.CreatedAt).Select(c=>new {c.Id,c.TicketId,author=c.AuthorUser!.FirstName+" "+c.AuthorUser.LastName,role=c.AuthorUser.Role.ToString(),text=c.CommentText,isInternal=c.IsInternalOnly,time=c.CreatedAt})});});
app.MapPost("/api/tickets",async(TicketInput x,HvacDbContext db)=>{var t=new ServiceTicket {TicketNumber=x.TicketNumber,CanonicalCustomerId=x.CanonicalCustomerId,SiteLocationId=x.SiteLocationId,AssetEquipmentId=x.AssetEquipmentId,VendorId=x.VendorId,Title=x.Title,Description=x.Description,Priority=x.Priority,RaisedByUserId=x.RaisedByUserId}; db.ServiceTickets.Add(t); await db.SaveChangesAsync(); return Results.Created($"/api/tickets/{t.Id}",t);});
app.MapPatch("/api/tickets/{id:int}",async(int id,TicketUpdate x,HvacDbContext db)=>{var t=await db.ServiceTickets.FindAsync(id); if(t is null)return Results.NotFound(); if(x.Status.HasValue){t.Status=x.Status.Value;if(x.Status==TicketStatus.Resolved)t.ResolvedAt=DateTime.UtcNow;if(x.Status==TicketStatus.Closed)t.ClosedAt=DateTime.UtcNow;} if(x.Priority.HasValue)t.Priority=x.Priority.Value; if(x.SLAState.HasValue)t.SLAState=x.SLAState.Value; if(x.AssignedTechnicianId.HasValue){t.AssignedTechnicianId=x.AssignedTechnicianId;t.AssignedAt=DateTime.UtcNow;} if(x.ResolutionNotes is not null)t.ResolutionNotes=x.ResolutionNotes; t.UpdatedAt=DateTime.UtcNow; await db.SaveChangesAsync(); return Results.Ok(t);});
app.MapPost("/api/tickets/{id:int}/claim", async (int id, TicketClaimInput input, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.CoordinatorId && u.IsActive &&
        (u.Role == UserRole.ServiceCoordinator || u.Role == UserRole.SuperAdmin));
    if (actor is null) return Results.BadRequest(new { message = "An active service coordinator or super admin is required." });
    var ticketExists = await db.ServiceTickets.AnyAsync(t => t.Id == id);
    if (!ticketExists) return Results.NotFound();
    var now = DateTime.UtcNow;
    await using var transaction = await db.Database.BeginTransactionAsync();
    var affected = await db.ServiceTickets.Where(t => t.Id == id && t.OwnerCoordinatorId == null && t.Status != TicketStatus.Closed)
        .ExecuteUpdateAsync(update => update.SetProperty(t => t.OwnerCoordinatorId, actor.Id)
            .SetProperty(t => t.ClaimedAt, now).SetProperty(t => t.UpdatedAt, now));
    if (affected == 0) return Results.Conflict(new { message = "Ticket is already claimed or closed." });
    db.TicketComments.Add(new TicketComment { TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
        CommentText = $"Ticket claimed by coordinator {actor.FirstName} {actor.LastName}." });
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(new { ticketId = id, ownerCoordinatorId = actor.Id, claimedAt = now });
});
app.MapPost("/api/tickets/{id:int}/takeover", async (int id, TicketTakeoverInput input, HvacDbContext db) => {
    var reason = input.Reason?.Trim() ?? "";
    if (reason.Length < 5 || reason.Length > 500)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["reason"] = ["Takeover reason must be between 5 and 500 characters."] });
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == input.CoordinatorId && u.IsActive && u.Role == UserRole.ServiceCoordinator);
    if (actor is null) return Results.BadRequest(new { message = "An active service coordinator is required." });
    var ticket = await db.ServiceTickets.AsNoTracking().FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (ticket.Status == TicketStatus.Closed) return Results.Conflict(new { message = "Closed tickets cannot be taken over." });
    if (!ticket.OwnerCoordinatorId.HasValue) return Results.Conflict(new { message = "Unclaimed tickets must be claimed from the dispatch queue." });
    if (ticket.OwnerCoordinatorId == actor.Id) return Results.Conflict(new { message = "You already own this ticket." });
    var previousOwner = ticket.OwnerCoordinatorId.HasValue
        ? await db.Users.Where(u => u.Id == ticket.OwnerCoordinatorId).Select(u => u.FirstName + " " + u.LastName).FirstOrDefaultAsync() : null;
    var now = DateTime.UtcNow;
    await using var transaction = await db.Database.BeginTransactionAsync();
    var affected = await db.ServiceTickets.Where(t => t.Id == id && t.OwnerCoordinatorId == ticket.OwnerCoordinatorId && t.Status != TicketStatus.Closed)
        .ExecuteUpdateAsync(update => update.SetProperty(t => t.OwnerCoordinatorId, actor.Id)
            .SetProperty(t => t.ClaimedAt, now).SetProperty(t => t.UpdatedAt, now));
    if (affected == 0) return Results.Conflict(new { message = "Ticket ownership changed; reload and try again." });
    db.TicketComments.Add(new TicketComment { TicketId = id, AuthorUserId = actor.Id, CommentType = CommentType.Assignment,
        CommentText = $"Ticket taken over from {previousOwner ?? "unassigned queue"} by {actor.FirstName} {actor.LastName}. Reason: {reason}" });
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(new { ticketId = id, ownerCoordinatorId = actor.Id, claimedAt = now });
});
app.MapPost("/api/tickets/{id:int}/comments",async(int id,CommentInput x,HvacDbContext db)=>{if(!await db.ServiceTickets.AnyAsync(t=>t.Id==id))return Results.NotFound(); var c=new TicketComment {TicketId=id,AuthorUserId=x.AuthorUserId,CommentText=x.CommentText,IsInternalOnly=x.IsInternalOnly}; db.TicketComments.Add(c); await db.SaveChangesAsync(); return Results.Created($"/api/tickets/{id}/comments/{c.Id}",c);});
app.MapGet("/api/comments",async(HvacDbContext db)=>Results.Ok(await db.TicketComments.Include(x=>x.AuthorUser).Include(x=>x.Ticket).OrderBy(x=>x.CreatedAt).Select(x=>new {x.Id,ticketId=x.Ticket!.TicketNumber,author=x.AuthorUser!.FirstName+" "+x.AuthorUser.LastName,role=x.AuthorUser.Role.ToString(),time=x.CreatedAt,text=x.CommentText,isInternal=x.IsInternalOnly}).ToListAsync()));
app.MapGet("/api/technicians", async (int? vendorId, HvacDbContext db) => {
    var query = db.Users.Where(x => x.Role == UserRole.Technician).Include(x => x.Vendor).AsQueryable();
    if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
    return Results.Ok(await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
        .Select(x => new { x.Id, x.EmployeeCode, x.FirstName, x.LastName, x.Email, x.PhoneNumber, x.Specialisation,
            x.AvailabilityStatus, x.VendorId, vendorCode = x.Vendor == null ? null : x.Vendor.VendorCode,
            vendorName = x.Vendor == null ? null : x.Vendor.BrandName, x.IsActive }).ToListAsync());
});
app.MapPost("/api/technicians", async (TechnicianInput x, HvacDbContext db) => {
    var email = x.Email?.Trim().ToLowerInvariant() ?? "";
    if (string.IsNullOrWhiteSpace(x.FirstName) || string.IsNullOrWhiteSpace(x.LastName) ||
        !email.Contains('@') || string.IsNullOrEmpty(x.Password) || x.Password.Length < 8 || string.IsNullOrWhiteSpace(x.Specialisation))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["First and last name, valid email, password (8+ characters), and specialisation are required."] });
    if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
    if (!await db.Vendors.AnyAsync(v => v.Id == x.VendorId && v.IsActive)) return Results.BadRequest(new { message = "Select an active vendor." });
    var employeeCode = string.IsNullOrWhiteSpace(x.EmployeeCode) ? $"TECH-{Guid.NewGuid():N}"[..13].ToUpperInvariant() : x.EmployeeCode.Trim();
    if (await db.Users.AnyAsync(u => u.EmployeeCode == employeeCode)) return Results.Conflict(new { message = "An account with this employee code already exists." });
    var user = new User { FirstName = x.FirstName.Trim(), LastName = x.LastName.Trim(), Email = email,
        PasswordHash = PasswordService.HashPassword(x.Password), PhoneNumber = x.PhoneNumber, VendorId = x.VendorId,
        Specialisation = x.Specialisation.Trim(), EmployeeCode = employeeCode, Role = UserRole.Technician,
        AvailabilityStatus = TechnicianAvailability.Available, IsActive = true };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Created($"/api/technicians/{user.Id}", StaffDto(user));
});
app.MapGet("/api/coordinators", async (int? vendorId, HvacDbContext db) => {
    var query = db.Users.Where(x => x.Role == UserRole.ServiceCoordinator).Include(x => x.Vendor).AsQueryable();
    if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
    return Results.Ok(await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
        .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.PhoneNumber, x.VendorId,
            vendorCode = x.Vendor == null ? null : x.Vendor.VendorCode, vendorName = x.Vendor == null ? null : x.Vendor.BrandName,
            x.IsActive, x.CreatedAt }).ToListAsync());
});
app.MapPost("/api/coordinators", async (CoordinatorInput x, HvacDbContext db) => {
    var email = x.Email?.Trim().ToLowerInvariant() ?? "";
    if (string.IsNullOrWhiteSpace(x.FirstName) || string.IsNullOrWhiteSpace(x.LastName) ||
        !email.Contains('@') || string.IsNullOrEmpty(x.Password) || x.Password.Length < 8)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["First and last name, valid email, and password (8+ characters) are required."] });
    if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
    var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == x.VendorId && v.IsActive && v.Status == VendorStatus.Active);
    if (vendor is null) return Results.BadRequest(new { message = "Select an active vendor." });
    var user = new User { FirstName = x.FirstName.Trim(), LastName = x.LastName.Trim(), Email = email,
        PasswordHash = PasswordService.HashPassword(x.Password), PhoneNumber = x.PhoneNumber,
        VendorId = vendor.Id, Role = UserRole.ServiceCoordinator, IsActive = true };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Created($"/api/coordinators/{user.Id}", StaffDto(user, vendor.BrandName, vendor.VendorCode));
});
app.MapGet("/api/onboarding",async(HvacDbContext db)=>Results.Ok(await db.VendorOnboardingChecklists.Include(x=>x.Vendor).OrderBy(x=>x.SortOrder).Select(x=>new {x.Id,x.VendorId,vendorCode=x.Vendor!.VendorCode,x.TaskCode,x.Phase,x.TaskDescription,x.SortOrder,x.IsCompleted,x.CompletedByUserId,x.CompletedAt}).ToListAsync()));
app.MapPatch("/api/onboarding/{id:int}",async(int id,OnboardingUpdate x,HvacDbContext db)=>{var c=await db.VendorOnboardingChecklists.FindAsync(id);if(c is null)return Results.NotFound();c.IsCompleted=x.IsCompleted;c.CompletedByUserId=x.IsCompleted?x.CompletedByUserId:null;c.CompletedAt=x.IsCompleted?DateTime.UtcNow:null;await db.SaveChangesAsync();return Results.Ok(c);});
app.MapGet("/api/imports",async(HvacDbContext db)=>Results.Ok(await db.ImportJobs.Include(x=>x.Vendor).OrderByDescending(x=>x.CreatedAt).Select(x=>new {x.Id,x.JobCode,x.EntityType,x.Status,x.OriginalFileName,x.TotalRows,x.ValidRows,x.WarningRows,x.ErrorRows,x.DuplicateRows,x.CreatedAt,vendorName=x.Vendor!.BrandName}).ToListAsync()));
app.MapPost("/api/imports", async (HttpRequest request, HvacDbContext db) => {
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0 || file.Length > 10 * 1024 * 1024) return Results.BadRequest(new { message = "Select a non-empty import file up to 10 MB." });
    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    if (extension is not ".csv" and not ".xlsx") return Results.BadRequest(new { message = "Only CSV and XLSX imports are supported." });
    if (!int.TryParse(form["vendorId"], out var vendorId) || !int.TryParse(form["uploadedByUserId"], out var userId) ||
        !await db.Vendors.AnyAsync(v => v.Id == vendorId) || !await db.Users.AnyAsync(u => u.Id == userId))
        return Results.BadRequest(new { message = "A valid vendor and signed-in user are required." });
    var tempPath = Path.Combine(Path.GetTempPath(), $"hvac-import-{Guid.NewGuid():N}{extension}");
    try {
        await using (var output = File.Create(tempPath)) await file.CopyToAsync(output);
        var rows = await ImportFileReader.ReadAsync(tempPath);
        await using var input = File.OpenRead(tempPath);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
        var job = new ImportJob { JobCode = $"IMP-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", VendorId = vendorId,
            EntityType = form["entityType"].ToString(), BatchDescription = form["batchDescription"].ToString(),
            OriginalFileName = Path.GetFileName(file.FileName), FileSizeBytes = file.Length, FileHash = hash,
            UploadedByUserId = userId, TotalRows = rows.Count, ValidRows = rows.Count, Status = ImportJobStatus.Uploaded };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync();
        for (var i = 0; i < rows.Count; i++) db.ImportRows.Add(new ImportRow { ImportJobId = job.Id, RowNumber = i + 1, RawDataJson = System.Text.Json.JsonSerializer.Serialize(rows[i]), ValidationStatus = "Valid" });
        await db.SaveChangesAsync();
        return Results.Created($"/api/imports/{job.Id}", new { job.Id, job.JobCode, job.TotalRows, job.Status, headers = rows.FirstOrDefault()?.Keys.ToArray() ?? Array.Empty<string>(), sample = rows.FirstOrDefault() });
    } catch (InvalidDataException ex) { return Results.BadRequest(new { message = ex.Message }); }
      catch (Exception ex) { return Results.BadRequest(new { message = $"Unable to parse import file: {ex.Message}" }); }
    finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
}).DisableAntiforgery();
app.MapPatch("/api/imports/{id:int}", async (int id, ImportUpdate x, HvacDbContext db) => {
    var job = await db.ImportJobs.FindAsync(id);
    if (job is null) return Results.NotFound();
    if (x.MappingConfigJson is not null) job.MappingConfigJson = x.MappingConfigJson;
    if (x.BatchDescription is not null) job.BatchDescription = x.BatchDescription;
    if (x.Status.HasValue) job.Status = x.Status.Value;
    if (x.Status == ImportJobStatus.Validated) {
        var rows = await db.ImportRows.Where(r => r.ImportJobId == id).OrderBy(r => r.RowNumber).ToListAsync();
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(job.MappingConfigJson)) {
            using var config = System.Text.Json.JsonDocument.Parse(job.MappingConfigJson);
            if (config.RootElement.TryGetProperty("fields", out var fieldMap) && fieldMap.ValueKind == System.Text.Json.JsonValueKind.Object)
                foreach (var field in fieldMap.EnumerateObject()) fields[field.Name] = field.Value.GetString() ?? "";
        }
        var required = job.EntityType switch {
            "Customers" => new[] { "customerName" },
            "Locations" => new[] { "siteName", "addressLine", "city", "state", "postalCode", "customerName" },
            "Assets" => new[] { "assetTag", "category", "manufacturer", "siteCode" },
            "Contracts" => new[] { "contractNumber", "customerName" },
            _ => Array.Empty<string>()
        };
        var issues = new List<object>();
        foreach (var row in rows) {
            var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(row.RawDataJson) ?? new();
            var mapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var rowIssues = new List<object>();
            foreach (var mapping in fields) {
                if (raw.TryGetValue(mapping.Key, out var value)) mapped[mapping.Value] = value;
            }
            foreach (var field in required) {
                if (!mapped.TryGetValue(field, out var value) || string.IsNullOrWhiteSpace(value))
                    rowIssues.Add(new { rowNumber = row.RowNumber, field, message = "Required mapped value is missing." });
            }
            row.MappedDataJson = System.Text.Json.JsonSerializer.Serialize(mapped);
            row.ValidationIssuesJson = System.Text.Json.JsonSerializer.Serialize(rowIssues);
            row.ValidationStatus = rowIssues.Count == 0 ? "Valid" : "Error";
            if (rowIssues.Count > 0) issues.AddRange(rowIssues);
        }
        job.TotalRows = rows.Count;
        job.ErrorRows = rows.Count(r => r.ValidationStatus == "Error");
        job.ValidRows = job.TotalRows - job.ErrorRows;
        job.WarningRows = 0;
        await db.SaveChangesAsync();
        return Results.Ok(new { job.Id, job.JobCode, totalRows = job.TotalRows, validRows = job.ValidRows, errorRows = job.ErrorRows, warningRows = job.WarningRows, issues });
    }
    await db.SaveChangesAsync();
    return Results.Ok(new { job.Id, job.JobCode, job.Status, job.MappingConfigJson });
});
app.MapPost("/api/imports/{id:int}/commit", async (int id, HvacDbContext db) => {
    var job = await db.ImportJobs.Include(j => j.Rows).FirstOrDefaultAsync(j => j.Id == id);
    if (job is null) return Results.NotFound();
    if (job.Status != ImportJobStatus.Validated || job.ErrorRows > 0)
        return Results.Conflict(new { message = "Validate the import and resolve all row errors before committing." });
    if (job.EntityType == "Contracts")
        return Results.BadRequest(new { message = "Contract rows can be staged and validated, but contract records are not supported by the current data model." });

    var created = 0;
    await using var transaction = await db.Database.BeginTransactionAsync();
    foreach (var row in job.Rows.Where(r => !r.IsProcessed)) {
        var values = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(row.MappedDataJson ?? "{}")
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        string Get(string key) => values.TryGetValue(key, out var value) ? value.Trim() : "";
        if (job.EntityType == "Customers") {
            var name = Get("customerName");
            var code = $"CUST-{Guid.NewGuid():N}"[..13].ToUpperInvariant();
            var customer = new CanonicalCustomer { CanonicalCode = code, CustomerName = name, NormalizedName = name.ToUpperInvariant(),
                PrimaryContactEmail = Get("primaryContactEmail") is { Length: > 0 } email ? email : null,
                PrimaryContactPhone = Get("primaryContactPhone") is { Length: > 0 } phone ? phone : null,
                BillingAddress = Get("billingAddress") is { Length: > 0 } address ? address : null };
            db.CanonicalCustomers.Add(customer);
            await db.SaveChangesAsync();
            var accountNumber = Get("localAccountNumber");
            if (accountNumber.Length > 0) db.BrandCustomerAccounts.Add(new BrandCustomerAccount {
                CanonicalCustomerId = customer.Id, VendorId = job.VendorId, LocalAccountNumber = accountNumber,
                LocalCustomerName = name, ContactEmail = customer.PrimaryContactEmail, ContactPhone = customer.PrimaryContactPhone,
                BillingAddress = customer.BillingAddress, SourceSystem = job.Vendor?.BrandName, FirstImportJobId = job.Id, LastImportJobId = job.Id
            });
            row.ResolvedCanonicalCustomerId = customer.Id;
        } else if (job.EntityType == "Locations") {
            var customerName = Get("customerName");
            var customer = await db.CanonicalCustomers.FirstOrDefaultAsync(c => c.CustomerName == customerName);
            if (customer is null) return Results.Conflict(new { message = $"Customer '{customerName}' was not found for row {row.RowNumber}." });
            db.SiteLocations.Add(new SiteLocation { SiteCode = $"LOC-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
                CanonicalCustomerId = customer.Id, PrimaryVendorId = job.VendorId, SiteName = Get("siteName"),
                AddressLine = Get("addressLine"), City = Get("city"), State = Get("state"), PostalCode = Get("postalCode") });
        } else if (job.EntityType == "Assets") {
            var siteCode = Get("siteCode");
            var site = await db.SiteLocations.FirstOrDefaultAsync(s => s.SiteCode == siteCode);
            if (site is null) return Results.Conflict(new { message = $"Site '{siteCode}' was not found for row {row.RowNumber}." });
            var sourceCategory = Get("category");
            var categoryText = new string(sourceCategory.Where(char.IsLetterOrDigit).ToArray());
            if (categoryText.Equals("WalkInCooler", StringComparison.OrdinalIgnoreCase))
                categoryText = nameof(AssetCategory.WalkInCoolerFreezer);
            if (categoryText.Equals("Rooftop", StringComparison.OrdinalIgnoreCase))
                categoryText = nameof(AssetCategory.RooftopUnit);
            if (!Enum.TryParse<AssetCategory>(categoryText, true, out var category))
                return Results.BadRequest(new { message = $"Unsupported asset category '{sourceCategory}' on row {row.RowNumber}." });
            db.AssetEquipment.Add(new AssetEquipment { AssetTag = Get("assetTag"), SiteLocationId = site.Id,
                Category = category, Manufacturer = Get("manufacturer"), ModelNumber = Get("modelNumber"),
                SerialNumber = Get("serialNumber"), SourceVendorId = job.VendorId });
        }
        row.IsProcessed = true;
        created++;
    }
    await db.SaveChangesAsync();
    job.Status = ImportJobStatus.Committed;
    job.CompletedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    return Results.Ok(new { job.Id, job.JobCode, status = job.Status.ToString(), recordsCreated = created });
});
app.MapGet("/api/duplicates",async(HvacDbContext db)=>Results.Ok(await db.DuplicateCandidates.Include(x=>x.ExistingCanonicalCustomer).Where(x=>x.Decision==DuplicateDecision.PendingReview).Select(x=>new {x.Id,x.DuplicateCode,x.CandidateName,x.AccountNumber,x.Email,x.Phone,x.ConfidenceScore,x.ConfidenceLevel,x.MatchReason,existingCustomer=x.ExistingCanonicalCustomer!.CustomerName,x.Decision}).ToListAsync()));
app.MapPost("/api/duplicates/{id:int}/decision",async(int id,DuplicateDecisionInput x,HvacDbContext db)=>{var d=await db.DuplicateCandidates.FindAsync(id); if(d is null)return Results.NotFound(); d.Decision=x.Decision;d.ReviewNotes=x.Notes;d.ReviewedByUserId=x.UserId;d.ReviewedAt=DateTime.UtcNow;await db.SaveChangesAsync();return Results.Ok(d);});
app.MapGet("/api/audit",async(HvacDbContext db)=>Results.Ok(await db.SiteLocationHistories.OrderByDescending(x=>x.EffectiveDate).Take(200).Select(x=>new {x.Id,x.SiteLocationId,x.ChangeType,x.ReasonNotes,x.EffectiveDate,x.ChangedByUserId}).ToListAsync()));
app.MapGet("/api/dashboard/summary",async(HvacDbContext db)=>Results.Ok(new {vendors=await db.Vendors.CountAsync(),customers=await db.CanonicalCustomers.CountAsync(),locations=await db.SiteLocations.CountAsync(),assets=await db.AssetEquipment.CountAsync(),openTickets=await db.ServiceTickets.CountAsync(x=>x.Status==TicketStatus.Open||x.Status==TicketStatus.Assigned||x.Status==TicketStatus.InProgress),slaBreaches=await db.ServiceTickets.CountAsync(x=>x.SLAState==SLAState.Breached),pendingDuplicates=await db.DuplicateCandidates.CountAsync(x=>x.Decision==DuplicateDecision.PendingReview)}));
app.Run();

static object UserDto(User u)=>new {u.Id,email=u.Email,name=$"{u.FirstName} {u.LastName}",u.FirstName,u.LastName,role=u.Role.ToString(),u.VendorId,vendorCode=u.Vendor?.VendorCode,vendorName=u.Vendor?.BrandName,u.CustomerId,customerName=u.Customer?.CustomerName,u.EmployeeCode,u.Specialisation};
static object StaffDto(User u, string? vendorName = null, string? vendorCode = null) => new {
    u.Id, u.EmployeeCode, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.Specialisation,
    role = u.Role.ToString(), u.VendorId, vendorCode = u.Vendor?.VendorCode ?? vendorCode,
    vendorName = u.Vendor?.BrandName ?? vendorName, u.IsActive, u.CreatedAt
};
record LoginRequest(string Email,string Password);
record SignupRequest(string Name,string Email,string Password);
record VendorInput(string VendorCode,string BrandName,string Region,string? LegalEntityName,string? PrimaryContactName,string? PrimaryContactEmail,string? PrimaryContactPhone);
record CustomerInput(string CanonicalCode,string CustomerName,CustomerType CustomerType,string? PrimaryContactName,string? PrimaryContactEmail,string? PrimaryContactPhone,string? BillingAddress);
record LocationInput(string SiteCode,int CanonicalCustomerId,int? PrimaryVendorId,string SiteName,string AddressLine,string City,string State,string PostalCode,string? SiteContactName,string? SiteContactPhone,string? AccessInstructions,string? TimeZone,string? OperatingHours);
record AssetInput(string AssetTag,int SiteLocationId,AssetCategory Category,string Manufacturer,string? ModelNumber,string? SerialNumber,string? RefrigerantType,DateOnly? InstallDate,DateOnly? WarrantyEndDate,AssetStatus? Status);
record TicketInput(string TicketNumber,int CanonicalCustomerId,int SiteLocationId,int AssetEquipmentId,int? VendorId,string Title,string? Description,TicketPriority Priority,int? RaisedByUserId);
record TicketUpdate(TicketStatus? Status,TicketPriority? Priority,SLAState? SLAState,int? AssignedTechnicianId,string? ResolutionNotes);
record TicketClaimInput(int CoordinatorId);
record TicketTakeoverInput(int CoordinatorId,string? Reason);
record CommentInput(int AuthorUserId,string CommentText,bool IsInternalOnly);
record DuplicateDecisionInput(DuplicateDecision Decision,string? Notes,int? UserId);
record VendorUpdate(VendorStatus? Status,OnboardingPhase? OnboardingPhase,DateOnly? CutoverDate);
record OnboardingUpdate(bool IsCompleted,int? CompletedByUserId);
record TechnicianInput(string? FirstName,string? LastName,string? Email,string? Password,string? PhoneNumber,int VendorId,string? Specialisation,string? EmployeeCode = null);
record CoordinatorInput(string? FirstName,string? LastName,string? Email,string? Password,string? PhoneNumber,int VendorId);
record ImportUpdate(ImportJobStatus? Status,string? MappingConfigJson,string? BatchDescription);
