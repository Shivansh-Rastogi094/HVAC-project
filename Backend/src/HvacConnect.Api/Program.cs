using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using HvacConnect.ConsoleApp;
using HvacConnect.Core.Validation;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);
var connection = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=127.0.0.1;Port=5433;Database=hvac;Username=admin;Password=admin123";
builder.Services.AddDbContext<HvacDbContext>(o => o.UseNpgsql(connection,
    x => x.MigrationsHistoryTable("__EFMigrationsHistory", HvacDbContext.SchemaName)).UseSnakeCaseNamingConvention());
builder.Services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(o => {
    o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme { Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
        Description = "Paste the accessToken returned by POST /api/auth/login." });
    o.AddSecurityRequirement(new OpenApiSecurityRequirement { [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = [] });
});
builder.Services.ConfigureHttpJsonOptions(o => o.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// JWT authentication: 15-minute access tokens + rotating 7-day refresh tokens (see JwtTokenService).
var jwtOptions = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
using (var loggerFactory = LoggerFactory.Create(l => l.AddConsole()))
    builder.Services.AddSingleton(new JwtTokenService(jwtOptions, JwtTokenService.ResolveSigningKey(jwtOptions, loggerFactory.CreateLogger("HvacConnect.Api.Jwt"))));
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<JwtTokenService>((o, tokens) => {
    o.MapInboundClaims = false;
    o.TokenValidationParameters = tokens.ValidationParameters;
});
// Every endpoint requires a valid access token unless it is explicitly marked AllowAnonymous.
builder.Services.AddAuthorization(o => {
    o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
    RolePolicies.Register(o);
});
var app = builder.Build();
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
// Protected endpoints: the filter ties actingUserId-style request fields to the token's user.
var api = app.MapGroup(string.Empty).AddEndpointFilter<ActorBindingFilter>();
ApiConsoleEndpoints.Map(api);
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
app.MapGet("/api/health", () => Results.Ok(new { status = "ok", service = "HvacConnect.Api" })).AllowAnonymous();

app.MapPost("/api/auth/login", async (LoginRequest request, HvacDbContext db, JwtTokenService tokens) => {
    if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password)) return Results.Unauthorized();
    var email = request.Email.Trim().ToLowerInvariant();
    var user = await db.Users.Include(x => x.Vendor).Include(x => x.Customer).SingleOrDefaultAsync(x => x.Email == email);
    if (user is null || !user.IsActive) return Results.Unauthorized();
    var now = DateTime.UtcNow;
    if (user.LockoutEndAt > now) return Results.Json(new { message = "Account temporarily locked after failed login attempts." }, statusCode: StatusCodes.Status423Locked);
    if (!PasswordService.VerifyPassword(request.Password, user.PasswordHash)) {
        user.FailedLoginCount++;
        if (user.FailedLoginCount >= 5) { user.LockoutEndAt = now.AddMinutes(15); user.FailedLoginCount = 0; }
        await db.SaveChangesAsync(); return Results.Unauthorized();
    }
    user.FailedLoginCount = 0; user.LockoutEndAt = null; user.LastLoginAt = now;
    var refresh = tokens.AddRefreshToken(db, user.Id);
    await db.SaveChangesAsync();
    return Results.Ok(SessionDto(user, tokens.CreateAccessToken(user), refresh));
}).AllowAnonymous();
// Signup only creates the account; no session is issued, so the user must sign in through /api/auth/login.
app.MapPost("/api/auth/signup", async (SignupRequest request, HvacDbContext db) => {
    var email = request.Email?.Trim().ToLowerInvariant() ?? "";
    var names = request.Name?.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
    var firstName = request.FirstName?.Trim() ?? names.ElementAtOrDefault(0) ?? "";
    var lastName = request.LastName?.Trim() ?? names.ElementAtOrDefault(1) ?? "";
    var company = request.CompanyName?.Trim() ?? "";
    var address = request.BillingAddress?.Trim() ?? "";
    var problems = new Dictionary<string, string[]>();
    if (!InputValidator.ValidatePersonName(firstName, "First name").isValid) problems["firstName"] = [InputValidator.ValidatePersonName(firstName, "First name").errorMessage];
    if (!InputValidator.ValidatePersonName(lastName, "Last name").isValid) problems["lastName"] = [InputValidator.ValidatePersonName(lastName, "Last name").errorMessage];
    if (!InputValidator.ValidateEmail(email).isValid) problems["email"] = ["Enter a valid email address."];
    if (!InputValidator.ValidatePassword(request.Password).isValid) problems["password"] = [InputValidator.ValidatePassword(request.Password).errorMessage];
    if (!InputValidator.ValidateOrganizationName(company, "Company name", 2, 200).isValid) problems["companyName"] = ["Company name must be 2–200 characters and contain a letter."];
    if (!InputValidator.ValidateRequiredText(address, "Billing address", 5, 255).isValid) problems["billingAddress"] = ["Billing address must be 5–255 characters."];
    if (problems.Count > 0) return Results.ValidationProblem(problems);
    if (await db.Users.AnyAsync(x => x.Email == email))
        return Results.Conflict(new { message = "An account with this email already exists." });
    string customerCode;
    do { customerCode = $"CUST-{Random.Shared.Next(10000, 100000)}"; }
    while (await db.CanonicalCustomers.AnyAsync(c => c.CanonicalCode == customerCode));
    await using var transaction = await db.Database.BeginTransactionAsync();
    var customer = new CanonicalCustomer {
        CanonicalCode = customerCode, CustomerName = company,
        NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(company), PrimaryContactName = $"{firstName} {lastName}",
        PrimaryContactEmail = email, BillingAddress = address, CustomerType = CustomerType.Commercial,
        IsSelfRegistered = true, Status = CustomerStatus.Active
    };
    db.CanonicalCustomers.Add(customer); await db.SaveChangesAsync();
    var user = new User { FirstName = firstName, LastName = lastName, Email = email,
        PasswordHash = PasswordService.HashPassword(request.Password!), Role = UserRole.EndUser, IsActive = true, CustomerId = customer.Id };
    db.Users.Add(user); await db.SaveChangesAsync();
    await transaction.CommitAsync();
    user.Customer = customer;
    return Results.Created("/api/auth/me", new { user = UserDto(user) });
}).AllowAnonymous();
app.MapPost("/api/auth/refresh", async (RefreshRequest request, HvacDbContext db, JwtTokenService tokens) => {
    var rotated = await tokens.RotateRefreshTokenAsync(db, request.RefreshToken);
    if (rotated is not { } session) return Results.Unauthorized();
    return Results.Ok(SessionDto(session.User, tokens.CreateAccessToken(session.User), session.Refresh));
}).AllowAnonymous();
// Anonymous so a client whose access token already expired can still revoke its refresh token.
app.MapPost("/api/auth/logout", async (RefreshRequest request, HvacDbContext db, JwtTokenService tokens) => {
    await tokens.RevokeAsync(db, request.RefreshToken); return Results.NoContent();
}).AllowAnonymous();
api.MapGet("/api/auth/me", async (HttpContext http, HvacDbContext db) => {
    var id = HvacClaims.UserId(http.User);
    var u = await db.Users.Include(x=>x.Vendor).Include(x=>x.Customer).FirstOrDefaultAsync(x=>x.Id==id && x.IsActive);
    return u is null ? Results.Unauthorized() : Results.Ok(UserDto(u));
});

// Read endpoints return compact DTOs, avoiding EF navigation cycles and keeping the wire format stable.
api.MapGet("/api/vendors", async (HttpContext http, HvacDbContext db) => {
    var showContacts = RolePolicies.IsStaff(http.User);
    return Results.Ok(await db.Vendors.OrderBy(x=>x.BrandName).Select(x=>new { x.Id,x.VendorCode,x.BrandName,x.Region,x.Status,x.OnboardingPhase,
        PrimaryContactName = showContacts ? x.PrimaryContactName : null, PrimaryContactEmail = showContacts ? x.PrimaryContactEmail : null,
        PrimaryContactPhone = showContacts ? x.PrimaryContactPhone : null, x.IsActive }).ToListAsync());
});
api.MapPost("/api/vendors", async (VendorInput x, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.ActingUserId && u.IsActive);
    if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
    var name = x.BrandName?.Trim() ?? ""; var region = x.Region?.Trim() ?? "";
    if (!InputValidator.ValidateOrganizationName(name, "Vendor name", 2, 150).isValid || region.Length is < 2 or > 100)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["vendor"] = ["Vendor name must be 2–150 characters; region must be 2–100 characters."] });
    var contactNameCheck=InputValidator.ValidateContactName(x.PrimaryContactName,"Primary contact name",required:false);
    var contactEmailCheck=InputValidator.ValidateEmail(x.PrimaryContactEmail);var contactPhoneCheck=InputValidator.ValidatePhone(x.PrimaryContactPhone);
    if(!contactNameCheck.isValid||!contactEmailCheck.isValid||!contactPhoneCheck.isValid)return Results.ValidationProblem(new Dictionary<string,string[]> { ["primaryContact"]=["Enter a valid contact name, contact email, and 10-digit contact phone."] });
    var adminGiven = !string.IsNullOrWhiteSpace(x.AdminEmail);
    if (!adminGiven) return Results.ValidationProblem(new Dictionary<string,string[]> { ["admin"]=["An initial Vendor Admin login is required."] });
    if (adminGiven) {
        var emailResult = InputValidator.ValidateEmail(x.AdminEmail); var pwResult = InputValidator.ValidatePassword(x.AdminPassword);
        if (!emailResult.isValid || !pwResult.isValid || !InputValidator.ValidatePersonName(x.AdminFirstName, "Admin first name").isValid || !InputValidator.ValidatePersonName(x.AdminLastName, "Admin last name").isValid)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["admin"] = ["A valid admin first/last name, email, and strong password are required."] });
        if (await db.Users.AnyAsync(u => u.Email == x.AdminEmail!.Trim().ToLowerInvariant())) return Results.Conflict(new { message = "An account with this admin email already exists." });
    }
    var prefix = new string(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w => w.FirstOrDefault()).Where(char.IsLetter).Take(3).ToArray()).ToUpperInvariant();
    if (prefix.Length < 3) prefix = (prefix + "VND")[..3];
    string code; do { code = $"{prefix}-{Random.Shared.Next(100, 1000)}"; } while (await db.Vendors.AnyAsync(v => v.VendorCode == code));
    var v = new Vendor { VendorCode = code, BrandName = name, Region = region, LegalEntityName = string.IsNullOrWhiteSpace(x.LegalEntityName) ? name + " LLC" : x.LegalEntityName.Trim(),
        PrimaryContactName = x.PrimaryContactName, PrimaryContactEmail = x.PrimaryContactEmail, PrimaryContactPhone = x.PrimaryContactPhone,
        Status = VendorStatus.Active, OnboardingPhase = OnboardingPhase.Phase1_Coexist, IsActive = true };
    var now = DateTime.UtcNow;
    var templates = new (string Code,string Phase,string Description,int Order,bool Auto)[] {
        ("vendor_profile","Phase 1","Vendor profile and primary contact recorded",1,true),
        ("imports_staged","Phase 1","Customer, site and asset import jobs staged with confirmed mappings",2,true),
        ("duplicates_resolved","Phase 1","All imported duplicate candidates reviewed and resolved",3,true),
        ("registry_committed","Phase 1","Customer, site and asset records committed to the registry",4,true),
        ("coexistence_verified","Phase 1","Coexistence verified; legacy system remains primary",5,false),
        ("quality_95","Phase 2","At least 95% of customer, site, and asset data is valid",1,true),
        ("cutover_approval","Phase 2","Cutover date and business approval recorded",2,false),
        ("technician_readiness","Phase 2","Technicians have completed training and a sample ticket",3,false),
        ("reconciliation","Phase 2","Final customer, site, and asset data review completed",4,false),
        ("production_cutover","Phase 2","Vendor is ready to handle live service work in HVAC Connect",5,false) };
    await using var tx = await db.Database.BeginTransactionAsync();
    db.Vendors.Add(v); await db.SaveChangesAsync();
    db.VendorOnboardingChecklists.AddRange(templates.Select(t => new VendorOnboardingChecklist { VendorId = v.Id, TaskCode = t.Code, Phase = t.Phase,
        TaskDescription = t.Description, SortOrder = t.Order, IsCompleted = t.Code == "vendor_profile", CompletedByUserId = t.Code == "vendor_profile" ? actor?.Id : null,
        CompletedAt = t.Code == "vendor_profile" ? now : null }));
    if (adminGiven) db.Users.Add(new User { Email = x.AdminEmail!.Trim().ToLowerInvariant(), FirstName = x.AdminFirstName!.Trim(), LastName = x.AdminLastName!.Trim(),
        PasswordHash = PasswordService.HashPassword(x.AdminPassword!), Role = UserRole.VendorAdmin, VendorId = v.Id, IsActive = true });
    await db.SaveChangesAsync(); await tx.CommitAsync();
    return Results.Created($"/api/vendors/{v.Id}", new { v.Id,v.VendorCode,v.BrandName,v.Region,v.Status,v.OnboardingPhase,adminCreated = adminGiven });
});
api.MapGet("/api/vendors/{id:int}", async (int id,HttpContext http,HvacDbContext db)=> { if(!RolePolicies.IsStaff(http.User)||!RolePolicies.CanAccessVendor(http.User,id))return ApiResults.Forbidden(); var v=await db.Vendors.Include(x=>x.Checklists).FirstOrDefaultAsync(x=>x.Id==id); return v is null?Results.NotFound():Results.Ok(new {v.Id,v.VendorCode,v.BrandName,v.Region,v.Status,v.OnboardingPhase,Checklists=v.Checklists.OrderBy(c=>c.Phase).ThenBy(c=>c.SortOrder).Select(c=>new {c.Id,c.TaskCode,c.Phase,c.TaskDescription,c.SortOrder,c.IsCompleted,c.CompletedByUserId,c.CompletedAt})}); });
api.MapPatch("/api/vendors/{id:int}",async(int id,VendorUpdate x,HvacDbContext db)=>{var v=await db.Vendors.FindAsync(id);if(v is null)return Results.NotFound();if(x.OnboardingPhase.HasValue)v.OnboardingPhase=x.OnboardingPhase.Value;if(x.Status.HasValue)v.Status=x.Status.Value;if(x.CutoverDate.HasValue)v.CutoverDate=x.CutoverDate;await db.SaveChangesAsync();return Results.Ok(v);}).RequireAuthorization(RolePolicies.SuperAdmin);
api.MapGet("/api/customers", async (int actingUserId, HvacDbContext db)=>{ var actor=await ApiScope.ActorAsync(db,actingUserId); if(actor is null)return Results.Unauthorized(); return Results.Ok(await ApiScope.Customers(db,actor).OrderBy(x=>x.CustomerName).Select(x=>new {x.Id,x.CanonicalCode,x.CustomerName,x.CustomerType,x.PrimaryContactName,x.PrimaryContactEmail,x.PrimaryContactPhone,x.BillingAddress,x.Status}).ToListAsync()); });
api.MapGet("/api/brand-accounts",async(int actingUserId,HvacDbContext db)=>{ var actor=await ApiScope.ActorAsync(db,actingUserId); if(actor is null)return Results.Unauthorized(); return Results.Ok(await ApiScope.BrandAccounts(db,actor).Include(x=>x.CanonicalCustomer).Include(x=>x.Vendor).Select(x=>new {x.Id,canonicalCustomerId=x.CanonicalCustomerId,canonicalCode=x.CanonicalCustomer!.CanonicalCode,x.VendorId,vendorCode=x.Vendor!.VendorCode,vendorName=x.Vendor.BrandName,x.LocalAccountNumber,x.AccountStatus}).ToListAsync()); });
api.MapPost("/api/customers",async(CustomerInput x,HvacDbContext db)=>{var c=new CanonicalCustomer {CanonicalCode=x.CanonicalCode,CustomerName=x.CustomerName,NormalizedName=x.CustomerName.Trim().ToUpper(),CustomerType=x.CustomerType,PrimaryContactName=x.PrimaryContactName,PrimaryContactEmail=x.PrimaryContactEmail,PrimaryContactPhone=x.PrimaryContactPhone,BillingAddress=x.BillingAddress}; db.CanonicalCustomers.Add(c); await db.SaveChangesAsync(); return Results.Created($"/api/customers/{c.Id}",c);}).RequireAuthorization(RolePolicies.SuperAdmin);
api.MapGet("/api/locations",async(int actingUserId,HvacDbContext db)=>{ var actor=await ApiScope.ActorAsync(db,actingUserId); if(actor is null)return Results.Unauthorized(); return Results.Ok(await ApiScope.Locations(db,actor).Include(x=>x.Customer).Include(x=>x.PrimaryVendor).Select(x=>new {x.Id,x.SiteCode,x.SiteName,x.SiteType,x.CanonicalCustomerId,customerName=x.Customer!.CustomerName,x.PrimaryVendorId,vendorName=x.PrimaryVendor==null?null:x.PrimaryVendor.BrandName,x.AddressLine,x.City,x.State,x.PostalCode,x.TimeZone,x.OperatingHours,x.AccessInstructions,x.IsActive}).ToListAsync()); });
api.MapPost("/api/locations", async (LocationInput x, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.ActingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    var customerId = actor.Role == UserRole.EndUser ? actor.CustomerId : x.CanonicalCustomerId;
    if (!customerId.HasValue || !await db.CanonicalCustomers.AnyAsync(c => c.Id == customerId)) return Results.BadRequest(new { message = "Select an existing customer." });
    if(actor.Role==UserRole.VendorAdmin&&!await db.BrandCustomerAccounts.AnyAsync(a=>a.CanonicalCustomerId==customerId&&a.VendorId==actor.VendorId))return ApiResults.Forbidden();
    if(actor.Role==UserRole.ServiceCoordinator&&actor.VendorId.HasValue&&!await db.BrandCustomerAccounts.AnyAsync(a=>a.CanonicalCustomerId==customerId&&a.VendorId==actor.VendorId))return ApiResults.Forbidden();
    var required = new[] { (x.SiteName,"Site name",2,100), (x.AddressLine,"Address",5,200), (x.City,"City",2,75), (x.State,"State",3,15) };
    foreach (var field in required) { var v=InputValidator.ValidateRequiredText(field.Item1,field.Item2,field.Item3,field.Item4); if(!v.isValid)return Results.ValidationProblem(new Dictionary<string,string[]>{{field.Item2,[v.errorMessage]}}); }
    var postal = InputValidator.ValidatePostalCode(x.PostalCode?.Trim());
    if (!postal.isValid) return Results.ValidationProblem(new Dictionary<string,string[]> { ["postalCode"] = [postal.errorMessage] });
    var contact=InputValidator.ValidateRequiredText(x.SiteContactName,"Site contact name",2,100);
    if(!contact.isValid||!InputValidator.ValidatePhone(x.SiteContactPhone).isValid)return Results.ValidationProblem(new Dictionary<string,string[]> { ["siteContact"]=["A site contact name and valid phone number are required."] });
    var code = $"LOC-{Random.Shared.Next(10000,100000)}"; while (await db.SiteLocations.AnyAsync(s => s.SiteCode == code)) code = $"LOC-{Random.Shared.Next(10000,100000)}";
    var s = new SiteLocation { SiteCode=code,CanonicalCustomerId=customerId.Value,PrimaryVendorId=actor.Role==UserRole.VendorAdmin?actor.VendorId:null,
        SiteName=x.SiteName.Trim(),AddressLine=x.AddressLine.Trim(),City=x.City.Trim(),State=x.State.Trim(),PostalCode=x.PostalCode.Trim(),
        TimeZone=x.TimeZone??"America/New_York",OperatingHours=x.OperatingHours,SiteContactName=x.SiteContactName,SiteContactPhone=x.SiteContactPhone,AccessInstructions=x.AccessInstructions };
    db.SiteLocations.Add(s); await db.SaveChangesAsync(); return Results.Created($"/api/locations/{s.Id}",s);
});
api.MapGet("/api/assets",async(int actingUserId,HvacDbContext db)=>{ var actor=await ApiScope.ActorAsync(db,actingUserId); if(actor is null)return Results.Unauthorized(); return Results.Ok(await ApiScope.Assets(db,actor).Include(x=>x.SiteLocation).ThenInclude(x=>x!.Customer).Select(x=>new {x.Id,x.AssetTag,x.Category,x.Manufacturer,x.ModelNumber,x.SerialNumber,x.RefrigerantType,x.Status,x.SiteLocationId,locationName=x.SiteLocation!.SiteName,customerName=x.SiteLocation.Customer!.CustomerName,x.InstallDate,x.WarrantyEndDate}).ToListAsync()); });
api.MapPost("/api/assets", async (AssetInput x, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.ActingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    var site = await db.SiteLocations.FirstOrDefaultAsync(s => s.Id == x.SiteLocationId && s.IsActive);
    if (site is null || actor.Role == UserRole.EndUser && actor.CustomerId != site.CanonicalCustomerId ||
        actor.Role is UserRole.VendorAdmin or UserRole.ServiceCoordinator && actor.VendorId.HasValue && site.PrimaryVendorId != actor.VendorId) return ApiResults.Forbidden();
    var tagValidation=InputValidator.ValidateAssetTag(x.AssetTag); if(!tagValidation.isValid)return Results.ValidationProblem(new Dictionary<string,string[]> { ["assetTag"]=[tagValidation.errorMessage] });
    if(await db.AssetEquipment.AnyAsync(a=>a.AssetTag.ToLower()==x.AssetTag.Trim().ToLower()))return Results.Conflict(new {message="An equipment unit with this asset tag already exists."});
    var manufacturer=InputValidator.ValidateRequiredText(x.Manufacturer,"Manufacturer",2,100);if(!manufacturer.isValid)return Results.ValidationProblem(new Dictionary<string,string[]> { ["manufacturer"]=[manufacturer.errorMessage] });
    if(!InputValidator.ValidateOptionalText(x.ModelNumber,"Model number",100).isValid||!InputValidator.ValidateOptionalText(x.SerialNumber,"Serial number",100).isValid||!InputValidator.ValidateOptionalText(x.RefrigerantType,"Refrigerant type",30).isValid)return Results.ValidationProblem(new Dictionary<string,string[]> { ["equipment"]=["Model, serial, or refrigerant field exceeds the allowed length."] });
    var today=DateOnly.FromDateTime(DateTime.UtcNow);
    var a = new AssetEquipment { AssetTag=x.AssetTag.Trim(),SiteLocationId=x.SiteLocationId,Category=x.Category,Manufacturer=x.Manufacturer.Trim(),ModelNumber=x.ModelNumber,
        SerialNumber=x.SerialNumber,RefrigerantType=x.RefrigerantType,InstallDate=x.InstallDate??today,WarrantyEndDate=x.WarrantyEndDate??today.AddYears(1),
        SourceVendorId=actor.Role==UserRole.VendorAdmin?actor.VendorId:null,Status=x.Status??AssetStatus.Active };
    db.AssetEquipment.Add(a);await db.SaveChangesAsync();
    // Return a flat DTO: the tracked entity's SiteLocation <-> Assets navigation forms a cycle that System.Text.Json cannot serialize.
    return Results.Created($"/api/assets/{a.Id}",new {a.Id,a.AssetTag,a.Category,a.Manufacturer,a.ModelNumber,a.SerialNumber,a.RefrigerantType,a.Status,a.SiteLocationId,
        locationName=site.SiteName,a.InstallDate,a.WarrantyEndDate,a.SourceVendorId,a.CreatedAt});
});
api.MapGet("/api/tickets", async (int actingUserId, int? ownerCoordinatorId, int? assignedTechnicianId, int? vendorId, bool? unclaimedOnly, bool? myClaimed, TicketStatus? status, HvacDbContext db) => {
    var query = db.ServiceTickets.AsQueryable();
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    if (actor.Role == UserRole.EndUser) query = query.Where(t => t.CanonicalCustomerId == actor.CustomerId);
    else if (actor.Role == UserRole.Technician) query = query.Where(t => t.AssignedTechnicianId == actor.Id);
    else if (actor.Role == UserRole.VendorAdmin) query = query.Where(t => t.VendorId == actor.VendorId || t.RaisedByUser!.VendorId == actor.VendorId);
    else if (myClaimed == true) query = query.Where(t => t.OwnerCoordinatorId == actor.Id && t.Status != TicketStatus.Closed);
    if (ownerCoordinatorId.HasValue) query = query.Where(t => t.OwnerCoordinatorId == ownerCoordinatorId);
    if (assignedTechnicianId.HasValue) query = query.Where(t => t.AssignedTechnicianId == assignedTechnicianId);
    if (vendorId.HasValue) query = query.Where(t => t.VendorId == vendorId);
    if (unclaimedOnly == true) query = query.Where(t => t.OwnerCoordinatorId == null && t.Status != TicketStatus.Closed);
    if (status.HasValue) query = query.Where(t => t.Status == status);
    var rows = await query.Include(x=>x.Customer).Include(x=>x.SiteLocation).Include(x=>x.Asset).Include(x=>x.Vendor).Include(x=>x.AssignedTechnician).Include(x=>x.RaisedByUser).Include(x=>x.OwnerCoordinator).OrderBy(x=>x.TargetResolutionAt).Select(x=>new {x.Id,x.TicketNumber,x.Title,x.Description,x.Priority,x.Status,x.SLAState,x.CanonicalCustomerId,customerName=x.Customer!.CustomerName,customerCode=x.Customer.CanonicalCode,x.SiteLocationId,siteCode=x.SiteLocation!.SiteCode,locationName=x.SiteLocation.SiteName,x.AssetEquipmentId,assetTag=x.Asset!.AssetTag,x.VendorId,vendorCode=x.Vendor==null?null:x.Vendor.VendorCode,vendorName=x.Vendor==null?null:x.Vendor.BrandName,x.RaisedByUserId,raisedBy=x.RaisedByUser==null?null:x.RaisedByUser.FirstName+" "+x.RaisedByUser.LastName,x.AssignedTechnicianId,technicianName=x.AssignedTechnician==null?null:x.AssignedTechnician.FirstName+" "+x.AssignedTechnician.LastName,x.OwnerCoordinatorId,ownerCoordinator=x.OwnerCoordinator==null?null:x.OwnerCoordinator.FirstName+" "+x.OwnerCoordinator.LastName,x.ClaimedAt,x.AssignedByUserId,x.AssignedAt,x.TargetResolutionAt,x.ResolvedAt,x.ResolutionNotes,x.CreatedAt}).ToListAsync();
    var now = DateTime.UtcNow;
    return Results.Ok(rows.Select(t => new { t.Id,t.TicketNumber,t.Title,t.Description,t.Priority,t.Status,
        SLAState = t.TargetResolutionAt.HasValue ? SlaCalculator.ComputeState(t.CreatedAt,t.TargetResolutionAt.Value,t.ResolvedAt,now) : t.SLAState,
        t.CanonicalCustomerId,t.customerName,t.customerCode,t.SiteLocationId,t.siteCode,t.locationName,t.AssetEquipmentId,t.assetTag,t.VendorId,t.vendorCode,t.vendorName,
        t.RaisedByUserId,t.raisedBy,t.AssignedTechnicianId,t.technicianName,t.OwnerCoordinatorId,t.ownerCoordinator,t.ClaimedAt,t.AssignedByUserId,t.AssignedAt,t.TargetResolutionAt,t.ResolvedAt,t.ResolutionNotes,t.CreatedAt }));
});
api.MapGet("/api/tickets/{id:int}", async (int id, int actingUserId, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == actingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    var t = await db.ServiceTickets.Include(x=>x.Customer).Include(x=>x.SiteLocation).Include(x=>x.Asset).Include(x=>x.Vendor)
        .Include(x=>x.OwnerCoordinator).Include(x=>x.AssignedTechnician).Include(x=>x.AssignedByUser)
        .Include(x=>x.Comments).ThenInclude(x=>x.AuthorUser).FirstOrDefaultAsync(x=>x.Id==id);
    if (t is null) return Results.NotFound();
    var visible = actor.Role switch { UserRole.EndUser => t.CanonicalCustomerId == actor.CustomerId,
        UserRole.Technician => t.AssignedTechnicianId == actor.Id,
        UserRole.VendorAdmin => t.VendorId == actor.VendorId || t.RaisedByUserId == actor.Id,
        _ => true };
    if (!visible) return Results.NotFound();
    var now = DateTime.UtcNow;
    return Results.Ok(new { t.Id,t.TicketNumber,t.Title,t.Description,t.Priority,t.Status,
        SLAState = t.TargetResolutionAt.HasValue ? SlaCalculator.ComputeState(t.CreatedAt,t.TargetResolutionAt.Value,t.ResolvedAt,now) : t.SLAState,
        t.ResolutionNotes,t.CanonicalCustomerId,customerName=t.Customer?.CustomerName,t.SiteLocationId,siteName=t.SiteLocation?.SiteName,
        t.AssetEquipmentId,assetTag=t.Asset?.AssetTag,t.OwnerCoordinatorId,ownerCoordinator=t.OwnerCoordinator is null?null:$"{t.OwnerCoordinator.FirstName} {t.OwnerCoordinator.LastName}",
        t.AssignedTechnicianId,technician=t.AssignedTechnician is null?null:$"{t.AssignedTechnician.FirstName} {t.AssignedTechnician.LastName}",
        t.AssignedByUserId,assignedBy=t.AssignedByUser is null?null:$"{t.AssignedByUser.FirstName} {t.AssignedByUser.LastName}",t.AssignedAt,
        comments=t.Comments.Where(c=>actor.Role!=UserRole.EndUser||!c.IsInternalOnly).OrderBy(c=>c.CreatedAt).Select(c=>new {c.Id,c.TicketId,author=c.AuthorUser==null?"System":c.AuthorUser.FirstName+" "+c.AuthorUser.LastName,role=c.AuthorUser==null?"System":c.AuthorUser.Role.ToString(),commentType=c.CommentType.ToString(),text=c.CommentText,isInternal=c.IsInternalOnly,time=c.CreatedAt}) });
});
api.MapPost("/api/tickets", async (TicketInput x, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.ActingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    if(actor.Role is UserRole.Technician) return ApiResults.Forbidden();
    var site = await db.SiteLocations.FirstOrDefaultAsync(s => s.Id == x.SiteLocationId && s.IsActive);
    if (site is null || site.CanonicalCustomerId != x.CanonicalCustomerId) return Results.BadRequest(new { message = "Select an active site that belongs to the selected customer." });
    var asset = await db.AssetEquipment.FirstOrDefaultAsync(a => a.Id == x.AssetEquipmentId && a.SiteLocationId == site.Id && a.Status == AssetStatus.Active);
    if (asset is null) return Results.BadRequest(new { message = "Select an active asset registered at the selected site." });
    var titleCheck = InputValidator.ValidateRequiredText(x.Title, "Issue title", 3, 200);
    var descCheck = InputValidator.ValidateRequiredText(x.Description, "Description", 5, 2000);
    if (!titleCheck.isValid || !descCheck.isValid) return Results.ValidationProblem(new Dictionary<string, string[]> {
        ["title"] = titleCheck.isValid ? [] : [titleCheck.errorMessage], ["description"] = descCheck.isValid ? [] : [descCheck.errorMessage] });
    if (actor.Role == UserRole.EndUser && actor.CustomerId != site.CanonicalCustomerId) return ApiResults.Forbidden();
    if (actor.Role == UserRole.VendorAdmin && !await db.SiteLocations.AnyAsync(s => s.Id == site.Id && s.PrimaryVendorId == actor.VendorId)) return ApiResults.Forbidden();
    var (responseWindow, resolutionWindow) = SlaCalculator.GetDefaultDurations(x.Priority);
    var now = DateTime.UtcNow;
    var vendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId : null;
    await using var transaction = await db.Database.BeginTransactionAsync();
    var ticket = new ServiceTicket { TicketNumber = $"TKT-{Guid.NewGuid():N}"[..12].ToUpperInvariant(), CanonicalCustomerId = site.CanonicalCustomerId,
        SiteLocationId = site.Id, AssetEquipmentId = asset.Id, VendorId = vendorId, Title = x.Title.Trim(), Description = x.Description!.Trim(),
        Priority = x.Priority, Status = TicketStatus.Open, RaisedByUserId = actor?.Id ?? x.RaisedByUserId, TargetResponseAt = now.Add(responseWindow),
        TargetResolutionAt = now.Add(resolutionWindow), SLAState = SLAState.WithinSLA };
    db.ServiceTickets.Add(ticket); await db.SaveChangesAsync();
    if (actor is not null) db.TicketComments.Add(new TicketComment { TicketId = ticket.Id, AuthorUserId = actor.Id,
        CommentType = CommentType.StatusChange, CommentText = $"Ticket raised by {actor.FirstName} {actor.LastName} ({actor.Role})." });
    await db.SaveChangesAsync(); await transaction.CommitAsync();
    return Results.Created($"/api/tickets/{ticket.Id}", new { ticket.Id, ticket.TicketNumber, ticket.Status, ticket.Priority,
        ticket.CanonicalCustomerId, ticket.SiteLocationId, ticket.AssetEquipmentId, ticket.VendorId, ticket.TargetResponseAt, ticket.TargetResolutionAt });
});
api.MapPatch("/api/tickets/{id:int}", async (int id, TicketUpdate x, HvacDbContext db) => {
    if (x.Status.HasValue) return await ApiConsoleEndpoints.UpdateTicketStatus(id, new TicketStatusInput(x.ActingUserId, x.Status.Value, x.ResolutionNotes), db);
    if (x.AssignedTechnicianId.HasValue) return Results.BadRequest(new { message = "Use POST /api/tickets/{id}/assign to apply console assignment rules." });
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.ActingUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    var t = await db.ServiceTickets.FindAsync(id);
    if (t is null) return Results.NotFound();
    var canEdit = actor.Role == UserRole.SuperAdmin || actor.Role == UserRole.VendorAdmin && (t.VendorId == actor.VendorId || t.VendorId == null) ||
        actor.Role == UserRole.ServiceCoordinator && (t.OwnerCoordinatorId == actor.Id || t.OwnerCoordinatorId == null);
    if (!canEdit) return ApiResults.Forbidden();
    if (x.Priority.HasValue) t.Priority = x.Priority.Value;
    t.UpdatedAt = DateTime.UtcNow; await db.SaveChangesAsync(); return Results.Ok(t);
});
api.MapPost("/api/tickets/{id:int}/claim", async (int id, TicketClaimInput input, HvacDbContext db) => {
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
api.MapPost("/api/tickets/{id:int}/takeover", async (int id, TicketTakeoverInput input, HvacDbContext db) => {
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
api.MapPost("/api/tickets/{id:int}/comments", async (int id, CommentInput x, HvacDbContext db) => {
    var text = x.CommentText?.Trim() ?? "";
    if (text.Length < 2 || text.Length > 2000) return Results.ValidationProblem(new Dictionary<string, string[]> { ["commentText"] = ["Comment text must be 2–2000 characters."] });
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == x.AuthorUserId && u.IsActive);
    if (actor is null) return Results.Unauthorized();
    if (actor.Role == UserRole.EndUser && x.IsInternalOnly) return ApiResults.Forbidden();
    var ticket = await db.ServiceTickets.FirstOrDefaultAsync(t => t.Id == id);
    if (ticket is null) return Results.NotFound();
    if (actor.Role == UserRole.EndUser && ticket.CanonicalCustomerId != actor.CustomerId || actor.Role == UserRole.Technician && ticket.AssignedTechnicianId != actor.Id) return ApiResults.Forbidden();
    if (actor.Role == UserRole.VendorAdmin && ticket.VendorId != actor.VendorId) return ApiResults.Forbidden();
    var type = actor.Role switch { UserRole.ServiceCoordinator => CommentType.Assignment, UserRole.Technician => CommentType.Resolution,
        UserRole.SuperAdmin or UserRole.VendorAdmin => CommentType.StatusChange, _ => CommentType.UserComment };
    var c = new TicketComment { TicketId = id, AuthorUserId = actor.Id, CommentType = type, CommentText = text, IsInternalOnly = x.IsInternalOnly };
    db.TicketComments.Add(c); await db.SaveChangesAsync();
    return Results.Created($"/api/tickets/{id}/comments/{c.Id}", new { c.Id,c.TicketId,c.AuthorUserId,commentType=c.CommentType.ToString(),c.CommentText,c.IsInternalOnly,c.CreatedAt });
});
api.MapGet("/api/comments",async(int actingUserId,HvacDbContext db)=>{
    var actor=await db.Users.FirstOrDefaultAsync(u=>u.Id==actingUserId&&u.IsActive);if(actor is null)return Results.Unauthorized();
    var query=db.TicketComments.Include(c=>c.AuthorUser).Include(c=>c.Ticket).AsQueryable();
    if(actor.Role==UserRole.EndUser)query=query.Where(c=>c.Ticket!.CanonicalCustomerId==actor.CustomerId&&!c.IsInternalOnly);
    else if(actor.Role==UserRole.Technician)query=query.Where(c=>c.Ticket!.AssignedTechnicianId==actor.Id);
    else if(actor.Role==UserRole.VendorAdmin)query=query.Where(c=>c.Ticket!.VendorId==actor.VendorId||c.Ticket.RaisedByUser!.VendorId==actor.VendorId);
    return Results.Ok(await query.OrderBy(x=>x.CreatedAt).Select(x=>new {x.Id,ticketId=x.Ticket!.TicketNumber,author=x.AuthorUser!.FirstName+" "+x.AuthorUser.LastName,role=x.AuthorUser.Role.ToString(),commentType=x.CommentType.ToString(),time=x.CreatedAt,text=x.CommentText,isInternal=x.IsInternalOnly}).ToListAsync());
});
api.MapGet("/api/technicians", async (int actingUserId, int? vendorId, HvacDbContext db) => {
    var actor=await db.Users.FirstOrDefaultAsync(u=>u.Id==actingUserId&&u.IsActive);
    if(actor is null||actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator))return ApiResults.Forbidden();
    var query = db.Users.Where(x => x.Role == UserRole.Technician).Include(x => x.Vendor).AsQueryable();
    if(actor.Role==UserRole.VendorAdmin||actor.Role==UserRole.ServiceCoordinator&&actor.VendorId.HasValue)query=query.Where(x=>x.VendorId==actor.VendorId);
    if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
    return Results.Ok(await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
        .Select(x => new { x.Id, x.EmployeeCode, x.FirstName, x.LastName, x.Email, x.PhoneNumber, x.Specialisation,
            x.AvailabilityStatus, x.VendorId, vendorCode = x.Vendor == null ? null : x.Vendor.VendorCode,
            vendorName = x.Vendor == null ? null : x.Vendor.BrandName, x.IsActive }).ToListAsync());
});
api.MapPost("/api/technicians", async (TechnicianInput x, HvacDbContext db) => {
    var actor = await db.Users.FirstOrDefaultAsync(u=>u.Id==x.ActingUserId&&u.IsActive);
    if(actor is null||actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator))return ApiResults.Forbidden();
    // Vendor Admins and Service Coordinators can only add technicians to their own vendor: it is taken from the
    // actor, and any vendor in the request is ignored. Only Super Admins (or staff with no vendor) choose one.
    if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ApiResults.Forbidden();
    var vendorId = actor.Role is UserRole.VendorAdmin or UserRole.ServiceCoordinator && actor.VendorId.HasValue ? actor.VendorId.Value : x.VendorId;
    var email = x.Email?.Trim().ToLowerInvariant() ?? "";
    var firstCheck=InputValidator.ValidatePersonName(x.FirstName,"First name");var lastCheck=InputValidator.ValidatePersonName(x.LastName,"Last name");
    var emailCheck=InputValidator.ValidateEmail(email);var passwordCheck=InputValidator.ValidatePassword(x.Password);
    if (!firstCheck.isValid || !lastCheck.isValid || !emailCheck.isValid || !passwordCheck.isValid || string.IsNullOrWhiteSpace(x.Specialisation))
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["Enter valid first and last names, email, strong password, and specialisation."] });
    if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
    if (!await db.Vendors.AnyAsync(v => v.Id == vendorId && v.IsActive)) return Results.BadRequest(new { message = "Select an active vendor." });
    var employeeCode = string.IsNullOrWhiteSpace(x.EmployeeCode) ? $"TECH-{Guid.NewGuid():N}"[..13].ToUpperInvariant() : x.EmployeeCode.Trim();
    if (await db.Users.AnyAsync(u => u.EmployeeCode == employeeCode)) return Results.Conflict(new { message = "An account with this employee code already exists." });
    var user = new User { FirstName = x.FirstName!.Trim(), LastName = x.LastName!.Trim(), Email = email,
        PasswordHash = PasswordService.HashPassword(x.Password!), PhoneNumber = x.PhoneNumber, VendorId = vendorId,
        Specialisation = x.Specialisation.Trim(), EmployeeCode = employeeCode, Role = UserRole.Technician,
        AvailabilityStatus = TechnicianAvailability.Available, IsActive = true };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Created($"/api/technicians/{user.Id}", StaffDto(user));
});
api.MapGet("/api/coordinators", async (int actingUserId, int? vendorId, HvacDbContext db) => {
    var actor=await db.Users.FirstOrDefaultAsync(u=>u.Id==actingUserId&&u.IsActive);
    if(actor is null||actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator))return ApiResults.Forbidden();
    var query = db.Users.Where(x => x.Role == UserRole.ServiceCoordinator).Include(x => x.Vendor).AsQueryable();
    if(actor.Role is UserRole.VendorAdmin or UserRole.ServiceCoordinator)query=query.Where(x=>x.VendorId==actor.VendorId);
    if (vendorId.HasValue) query = query.Where(x => x.VendorId == vendorId);
    return Results.Ok(await query.OrderBy(x => x.LastName).ThenBy(x => x.FirstName)
        .Select(x => new { x.Id, x.FirstName, x.LastName, x.Email, x.PhoneNumber, x.VendorId,
            vendorCode = x.Vendor == null ? null : x.Vendor.VendorCode, vendorName = x.Vendor == null ? null : x.Vendor.BrandName,
            x.IsActive, x.CreatedAt }).ToListAsync());
});
api.MapPost("/api/coordinators", async (CoordinatorInput x, HvacDbContext db) => {
    var actor=await db.Users.FirstOrDefaultAsync(u=>u.Id==x.ActingUserId&&u.IsActive);
    if(actor is null||actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin))return ApiResults.Forbidden();
    // A Vendor Admin's coordinators always belong to their own vendor; any vendor in the request is ignored.
    if(actor.Role==UserRole.VendorAdmin&&!actor.VendorId.HasValue)return ApiResults.Forbidden();
    var vendorId = actor.Role == UserRole.VendorAdmin ? actor.VendorId!.Value : x.VendorId;
    var email = x.Email?.Trim().ToLowerInvariant() ?? "";
    var firstCheck=InputValidator.ValidatePersonName(x.FirstName,"First name");var lastCheck=InputValidator.ValidatePersonName(x.LastName,"Last name");
    var emailCheck=InputValidator.ValidateEmail(email);var passwordCheck=InputValidator.ValidatePassword(x.Password);
    if (!firstCheck.isValid || !lastCheck.isValid || !emailCheck.isValid || !passwordCheck.isValid)
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["request"] = ["Enter valid first and last names, email, and strong password."] });
    if (await db.Users.AnyAsync(u => u.Email == email)) return Results.Conflict(new { message = "An account with this email already exists." });
    var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId && v.IsActive && v.Status == VendorStatus.Active);
    if (vendor is null) return Results.BadRequest(new { message = "Select an active vendor." });
    var user = new User { FirstName = x.FirstName!.Trim(), LastName = x.LastName!.Trim(), Email = email,
        PasswordHash = PasswordService.HashPassword(x.Password!), PhoneNumber = x.PhoneNumber,
        VendorId = vendor.Id, Role = UserRole.ServiceCoordinator, IsActive = true };
    db.Users.Add(user);
    await db.SaveChangesAsync();
    return Results.Created($"/api/coordinators/{user.Id}", StaffDto(user, vendor.BrandName, vendor.VendorCode));
}).RequireAuthorization(RolePolicies.StaffManagement); // Service Coordinators cannot create other coordinators.
api.MapGet("/api/onboarding",async(HttpContext http,HvacDbContext db)=>Results.Ok(await db.VendorOnboardingChecklists.Include(x=>x.Vendor).Where(x=>RolePolicies.VendorFilter(http.User)==null||x.VendorId==RolePolicies.VendorFilter(http.User)).OrderBy(x=>x.SortOrder).Select(x=>new {x.Id,x.VendorId,vendorCode=x.Vendor!.VendorCode,x.TaskCode,x.Phase,x.TaskDescription,x.SortOrder,x.IsCompleted,x.CompletedByUserId,x.CompletedAt}).ToListAsync())).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapPatch("/api/onboarding/{id:int}", async (int id, OnboardingUpdate x, HvacDbContext db) => {
    var item = await db.VendorOnboardingChecklists.Include(c => c.Vendor).FirstOrDefaultAsync(c => c.Id == id);
    if (item is null) return Results.NotFound();
    var actorId = x.ActingUserId ?? x.CompletedByUserId;
    var actor = actorId.HasValue ? await db.Users.FirstOrDefaultAsync(u => u.Id == actorId && u.IsActive) : null;
    if (actor?.Role != UserRole.SuperAdmin) return ApiResults.Forbidden();
    var vendor = item.Vendor!;
    var locked = vendor.OnboardingPhase == OnboardingPhase.Completed || item.Phase == "Phase 1" && vendor.Phase1ApprovedAt.HasValue;
    if (locked) return Results.Conflict(new { message = $"{item.Phase} is approved or the vendor is fully unified." });
    if (x.TaskDescription is not null) {
        var validation = InputValidator.ValidateRequiredText(x.TaskDescription, "Milestone description", 5, 250);
        if (!validation.isValid) return Results.ValidationProblem(new Dictionary<string, string[]> { ["taskDescription"] = [validation.errorMessage] });
        item.TaskDescription = x.TaskDescription.Trim();
    }
    if (x.IsCompleted.HasValue) {
        if (item.TaskCode is "vendor_profile" or "imports_staged" or "duplicates_resolved" or "registry_committed" or "quality_95")
            return Results.Conflict(new { message = "Automatic checklist items must be completed by their underlying import or duplicate-review workflow." });
        if (item.Phase == "Phase 2" && !vendor.Phase1ApprovedAt.HasValue) return Results.Conflict(new { message = "Approve Phase 1 before changing Phase 2 milestones." });
        if (!x.IsCompleted.Value && item.TaskCode == "cutover_approval") { vendor.CutoverDate = null; vendor.OnboardingPhase = OnboardingPhase.Phase2_Planning; }
        if (x.IsCompleted.Value && item.TaskCode == "cutover_approval") {
            if (!x.CutoverDate.HasValue) return Results.ValidationProblem(new Dictionary<string, string[]> { ["cutoverDate"] = ["A cutover date is required to complete this milestone."] });
            vendor.CutoverDate = x.CutoverDate; vendor.OnboardingPhase = OnboardingPhase.Phase2_Cutover;
        }
        item.IsCompleted = x.IsCompleted.Value;
        item.CompletedByUserId = item.IsCompleted ? actor.Id : null;
        item.CompletedAt = item.IsCompleted ? DateTime.UtcNow : null;
    }
    await db.SaveChangesAsync(); return Results.Ok(item);
});
api.MapGet("/api/imports",async(HttpContext http,HvacDbContext db)=>{ var vendorFilter=RolePolicies.VendorFilter(http.User);
    return Results.Ok(await db.ImportJobs.Include(x=>x.Vendor).Where(x=>vendorFilter==null||x.VendorId==vendorFilter).OrderByDescending(x=>x.CreatedAt).Select(x=>new {x.Id,x.JobCode,x.EntityType,x.Status,x.OriginalFileName,x.TotalRows,x.ValidRows,x.WarningRows,x.ErrorRows,x.DuplicateRows,x.CreatedAt,vendorName=x.Vendor!.BrandName}).ToListAsync());
}).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapPost("/api/imports", async (HttpRequest request, HvacDbContext db) => {
    var form = await request.ReadFormAsync();
    var file = form.Files.GetFile("file");
    if (file is null || file.Length == 0 || file.Length > 10 * 1024 * 1024) return Results.BadRequest(new { message = "Select a non-empty import file up to 10 MB." });
    var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
    if (extension is not ".csv" and not ".xlsx") return Results.BadRequest(new { message = "Only CSV and XLSX imports are supported." });
    if (!int.TryParse(form["vendorId"], out var vendorId) || !int.TryParse(form["uploadedByUserId"], out var userId))
        return Results.BadRequest(new { message = "A valid vendor and signed-in user are required." });
    var actor = await db.Users.FirstOrDefaultAsync(u => u.Id == userId && u.IsActive);
    var vendor = await db.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId && v.IsActive);
    if (actor is null || vendor is null || actor.Role == UserRole.VendorAdmin && actor.VendorId != vendorId || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin))
        return ApiResults.Forbidden();
    var requestedType = form["entityType"].ToString();
    if (requestedType is not ("Customers" or "Sites" or "Locations" or "Assets")) return Results.BadRequest(new { message = "Entity type must be Customers, Sites, or Assets." });
    var tempPath = Path.Combine(Path.GetTempPath(), $"hvac-import-{Guid.NewGuid():N}{extension}");
    try {
        await using (var output = File.Create(tempPath)) await file.CopyToAsync(output);
        var rows = await ImportFileReader.ReadAsync(tempPath);
        await using var input = File.OpenRead(tempPath);
        var hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
        var job = new ImportJob { JobCode = $"IMP-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", VendorId = vendorId,
            EntityType = ApiImportMapping.EntityType(requestedType), BatchDescription = form["batchDescription"].ToString(),
            OriginalFileName = Path.GetFileName(file.FileName), FileSizeBytes = file.Length, FileHash = hash,
            UploadedByUserId = userId, TotalRows = rows.Count, ValidRows = rows.Count, Status = ImportJobStatus.Uploaded };
        db.ImportJobs.Add(job);
        await db.SaveChangesAsync();
        for (var i = 0; i < rows.Count; i++) db.ImportRows.Add(new ImportRow { ImportJobId = job.Id, RowNumber = i + 2, RawDataJson = System.Text.Json.JsonSerializer.Serialize(rows[i]), ValidationStatus = "Valid" });
        await db.SaveChangesAsync();
        return Results.Created($"/api/imports/{job.Id}", new { job.Id, job.JobCode, job.TotalRows, job.Status, headers = rows.FirstOrDefault()?.Keys.ToArray() ?? Array.Empty<string>(), sample = rows.FirstOrDefault() });
    } catch (InvalidDataException ex) { return Results.BadRequest(new { message = ex.Message }); }
      catch (Exception ex) { return Results.BadRequest(new { message = $"Unable to parse import file: {ex.Message}" }); }
    finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
}).DisableAntiforgery().RequireAuthorization(RolePolicies.DataOnboarding);
api.MapPatch("/api/imports/{id:int}", async (int id, ImportUpdate x, HttpContext http, HvacDbContext db) => {
    var job = await db.ImportJobs.FindAsync(id);
    if (job is null) return Results.NotFound();
    if (!RolePolicies.CanAccessVendor(http.User, job.VendorId)) return ApiResults.Forbidden();
    if (x.MappingConfigJson is not null) job.MappingConfigJson = x.MappingConfigJson;
    if (x.BatchDescription is not null) job.BatchDescription = x.BatchDescription;
    if (x.Status == ImportJobStatus.Validated) {
        if (job.Status == ImportJobStatus.Committed || await db.DuplicateCandidates.AnyAsync(c => c.ImportJobId == id && c.Decision != DuplicateDecision.PendingReview))
            return Results.Conflict(new { message = "This import has already been committed or duplicate decisions have started; create a new import to validate changed data." });
        var rows = await db.ImportRows.Where(r => r.ImportJobId == id).OrderBy(r => r.RowNumber).ToListAsync();
        var pending = await db.DuplicateCandidates.Where(c => c.ImportJobId == id && c.Decision == DuplicateDecision.PendingReview).ToListAsync();
        db.DuplicateCandidates.RemoveRange(pending);
        if (pending.Count > 0) await db.SaveChangesAsync();
        var required = job.EntityType switch { "Customers" => new[] { "customer_name" }, "Sites" => new[] { "customer_name","site_name","address","city","state","postal_code" },
            "Assets" => new[] { "customer_name","site_name","manufacturer" }, _ => Array.Empty<string>() };
        var errors = 0; var warnings = 0; var duplicateCount = 0; var issues = new List<object>();
        foreach (var row in rows) {
            var raw = System.Text.Json.JsonSerializer.Deserialize<Dictionary<string, string>>(row.RawDataJson) ?? new();
            var fields = ApiImportMapping.ReadMappings(job.MappingConfigJson, raw.Keys);
            var mapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var rowIssues = new List<string>();
            foreach (var mapping in fields) if (raw.TryGetValue(mapping.Key, out var value)) mapped[mapping.Value] = value?.Trim() ?? "";
            foreach (var field in required) {
                if (!mapped.TryGetValue(field, out var value) || string.IsNullOrWhiteSpace(value))
                    rowIssues.Add($"{field} is required.");
            }
            string Get(string key) => mapped.GetValueOrDefault(key, "").Trim();
            var customerNameValue=Get("customer_name");var siteNameValue=Get("site_name");var addressValue=Get("address");
            var emailValue=Get("email");var phoneValue=Get("phone");var contactPhoneValue=Get("contact_phone");
            var assetTagValue=Get("asset_tag");var serialValue=Get("serial_number");
            var name = job.EntityType switch { "Customers" => Get("customer_name"), "Sites" => Get("site_name"), _ => Get("asset_tag") };
            row.NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(name);
            if (rowIssues.Count == 0 && job.EntityType == "Customers") {
                if (!InputValidator.ValidateOrganizationName(name,"Customer name",2,200).isValid) rowIssues.Add("Customer name must be 2–200 characters and contain a letter.");
                if (Get("email").Length > 0 && !InputValidator.ValidateEmail(Get("email")).isValid) rowIssues.Add("Contact email is invalid.");
                if (Get("phone").Length > 0 && !InputValidator.ValidatePhone(Get("phone")).isValid) rowIssues.Add("Contact phone is invalid.");
                if (!InputValidator.ValidateContactName(Get("contact_name"),"Primary contact name",required:false).isValid) rowIssues.Add("Primary contact name is invalid.");
                if (!InputValidator.ValidateOptionalText(Get("billing_address"),"Billing address",255).isValid) rowIssues.Add("Billing address cannot exceed 255 characters.");
                if (Get("customer_type").Length>0&&!Enum.TryParse<CustomerType>(Get("customer_type"),true,out _)) rowIssues.Add("Customer type is unsupported.");
                if (rowIssues.Count == 0) {
                    var accountNumber=Get("account_number");
                    if(accountNumber.Length>0) {
                        var existingAccount=await db.BrandCustomerAccounts.Include(a=>a.CanonicalCustomer).FirstOrDefaultAsync(a=>a.VendorId==job.VendorId&&a.LocalAccountNumber==accountNumber);
                        if(existingAccount?.CanonicalCustomer is not null)await ApiImportMapping.AddDuplicateCandidate(db,job,row,existingAccount.CanonicalCustomerId,"Customers",name,Get("email"),Get("phone"),accountNumber,Get("billing_address"),(100,DuplicateConfidenceLevel.High,"Vendor local account number already exists."));
                    }
                    var existing = await db.CanonicalCustomers.OrderBy(c=>c.Id).ToListAsync();
                    var match = existing.Select(c => new { Customer=c, Result=DuplicateMatchingEngine.EvaluateMatch(name,Get("email"),Get("phone"),c.CustomerName,c.PrimaryContactEmail,c.PrimaryContactPhone) })
                        .FirstOrDefault(x=>x.Result.HasValue);
                    if (match is not null) await ApiImportMapping.AddDuplicateCandidate(db,job,row,match.Customer.Id,"Customers",name,Get("email"),Get("phone"),Get("account_number"),Get("billing_address"),match.Result!.Value);
                }
            } else if (rowIssues.Count == 0 && job.EntityType == "Sites") {
                var normalizedCustomer=DuplicateMatchingEngine.NormalizeCustomerName(customerNameValue);
                var customer = await db.CanonicalCustomers.FirstOrDefaultAsync(c => c.NormalizedName == normalizedCustomer || c.CustomerName.ToLower()==customerNameValue.ToLower());
                if (customer is null) rowIssues.Add("Customer was not found in the customer registry.");
                else {
                    if (Get("site_name").Length is <2 or >100) rowIssues.Add("Site name must be 2–100 characters.");
                    if (Get("address").Length is <5 or >200) rowIssues.Add("Address must be 5–200 characters.");
                    if (Get("city").Length is <2 or >75) rowIssues.Add("City must be 2–75 characters.");
                    if (!InputValidator.ValidateStateCode(Get("state")).isValid) rowIssues.Add("State must be a two-letter code.");
                    if (!InputValidator.ValidatePostalCode(Get("postal_code")).isValid) rowIssues.Add("Postal code is invalid.");
                    if(!InputValidator.ValidateContactName(Get("contact_name"),"Site contact name",required:false).isValid)rowIssues.Add("Site contact name is invalid.");
                    if(Get("contact_phone").Length>0&&!InputValidator.ValidatePhone(Get("contact_phone")).isValid)rowIssues.Add("Site contact phone is invalid.");
                    if (rowIssues.Count==0) {
                        var siteNameLower=siteNameValue.ToLower();var addressLower=addressValue.ToLower();
                        var existingSite=await db.SiteLocations.FirstOrDefaultAsync(s=>s.CanonicalCustomerId==customer.Id&&s.SiteName.ToLower()==siteNameLower&&s.AddressLine.ToLower()==addressLower);
                        if(existingSite is not null) await ApiImportMapping.AddDuplicateCandidate(db,job,row,customer.Id,"Sites",name,emailValue,contactPhoneValue,null,addressValue,(90,DuplicateConfidenceLevel.High,"Matching site name and street address"));
                    }
                }
            } else if (rowIssues.Count == 0 && job.EntityType == "Assets") {
                var normalizedCustomer=DuplicateMatchingEngine.NormalizeCustomerName(customerNameValue);
                var customer = await db.CanonicalCustomers.FirstOrDefaultAsync(c => c.NormalizedName == normalizedCustomer || c.CustomerName.ToLower()==customerNameValue.ToLower());
                var siteNameLower=siteNameValue.ToLower();
                var site = customer is null ? null : await db.SiteLocations.FirstOrDefaultAsync(s=>s.CanonicalCustomerId==customer.Id&&s.SiteName.ToLower()==siteNameLower);
                if(site is null) rowIssues.Add("Site was not found under the selected customer.");
                if(Get("manufacturer").Length is <2 or >100) rowIssues.Add("Manufacturer must be 2–100 characters.");
                if(Get("asset_tag").Length>0&&!InputValidator.ValidateAssetTag(Get("asset_tag")).isValid)rowIssues.Add("Asset tag is invalid.");
                if(!InputValidator.ValidateOptionalText(Get("model_number"),"Model number",100).isValid||!InputValidator.ValidateOptionalText(Get("serial_number"),"Serial number",100).isValid||!InputValidator.ValidateOptionalText(Get("refrigerant_type"),"Refrigerant type",30).isValid)rowIssues.Add("Equipment fields exceed their allowed lengths.");
                if(Get("category").Length>0&&!ApiImportMapping.TryAssetCategory(Get("category"),out _)) rowIssues.Add("Equipment category is unsupported.");
                if(rowIssues.Count==0&&site is not null) {
                    var assetTagLower=assetTagValue.ToLower();
                    var asset=await db.AssetEquipment.FirstOrDefaultAsync(a=>a.SiteLocationId==site.Id&&((assetTagValue.Length>0&&a.AssetTag.ToLower()==assetTagLower)||(serialValue.Length>0&&a.SerialNumber==serialValue)));
                    if(asset is not null) await ApiImportMapping.AddDuplicateCandidate(db,job,row,site.CanonicalCustomerId,"Assets",assetTagValue.Length>0?assetTagValue:Get("manufacturer"),null,null,null,null,(90,DuplicateConfidenceLevel.High,"Matching asset tag or serial number"));
                }
            }
            var hasDuplicate = await db.DuplicateCandidates.AnyAsync(c=>c.ImportRowId==row.Id&&c.Decision==DuplicateDecision.PendingReview);
            row.MappedDataJson = System.Text.Json.JsonSerializer.Serialize(mapped);
            row.ValidationIssuesJson = System.Text.Json.JsonSerializer.Serialize(rowIssues.Select(message=>new {rowNumber=row.RowNumber,message}));
            row.ValidationStatus = rowIssues.Count>0?"Error":hasDuplicate?"Warning":"Valid";
            if(rowIssues.Count>0){errors++;issues.AddRange(rowIssues.Select(message=>new{rowNumber=row.RowNumber,message}));}
            if(hasDuplicate){warnings++;duplicateCount++;}
        }
        job.TotalRows = rows.Count;
        job.ErrorRows = errors; job.ValidRows = rows.Count(r=>r.ValidationStatus=="Valid"); job.WarningRows=warnings; job.DuplicateRows=duplicateCount;
        job.Status = errors>0?ImportJobStatus.Mapped:duplicateCount>0?ImportJobStatus.DuplicateReview:ImportJobStatus.Validated;
        job.CurrentStage=3;
        await db.SaveChangesAsync();
        if(errors==0) await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(db,job.VendorId,job.UploadedByUserId);
        return Results.Ok(new { job.Id, job.JobCode, job.Status,totalRows = job.TotalRows, validRows = job.ValidRows, errorRows = job.ErrorRows, warningRows = job.WarningRows, duplicateRows=job.DuplicateRows, issues });
    }
    if (x.Status.HasValue && x.Status != ImportJobStatus.Validated) job.Status=x.Status.Value;
    await db.SaveChangesAsync();
    return Results.Ok(new { job.Id, job.JobCode, job.Status, job.MappingConfigJson });
}).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapPost("/api/imports/{id:int}/commit", async (int id, HttpContext http, HvacDbContext db) => {
    var job = await db.ImportJobs.Include(j => j.Rows).Include(j=>j.Vendor).FirstOrDefaultAsync(j => j.Id == id);
    if (job is null) return Results.NotFound();
    if (!RolePolicies.CanAccessVendor(http.User, job.VendorId)) return ApiResults.Forbidden();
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
            var customer = new CanonicalCustomer { CanonicalCode = code, CustomerName = name, NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(name),
                CustomerType = Enum.TryParse<CustomerType>(Get("customer_type"),true,out var customerType)?customerType:CustomerType.Commercial,
                PrimaryContactName = Get("contact_name") is { Length: > 0 } contact ? contact : null,
                PrimaryContactEmail = Get("email") is { Length: > 0 } email ? email : null,
                PrimaryContactPhone = Get("phone") is { Length: > 0 } phone ? phone : null,
                BillingAddress = Get("billing_address") is { Length: > 0 } address ? address : null };
            db.CanonicalCustomers.Add(customer);
            await db.SaveChangesAsync();
            var accountNumber = Get("account_number");
            if (accountNumber.Length > 0) {
                var account=await db.BrandCustomerAccounts.FirstOrDefaultAsync(a=>a.VendorId==job.VendorId&&a.LocalAccountNumber==accountNumber);
                if(account is null) db.BrandCustomerAccounts.Add(new BrandCustomerAccount { CanonicalCustomerId=customer.Id,VendorId=job.VendorId,
                    LocalAccountNumber=accountNumber,LocalCustomerName=name,ContactEmail=customer.PrimaryContactEmail,ContactPhone=customer.PrimaryContactPhone,
                    BillingAddress=customer.BillingAddress,SourceSystem=job.Vendor?.BrandName,FirstImportJobId=job.Id,LastImportJobId=job.Id });
                else { account.CanonicalCustomerId=customer.Id;account.LocalCustomerName=name;account.ContactEmail=customer.PrimaryContactEmail;account.ContactPhone=customer.PrimaryContactPhone;account.BillingAddress=customer.BillingAddress;account.LastImportJobId=job.Id; }
            }
            row.ResolvedCanonicalCustomerId = customer.Id;
        } else if (job.EntityType is "Sites" or "Locations") {
            var customerName = Get("customer_name");
            var normalizedCustomer=DuplicateMatchingEngine.NormalizeCustomerName(customerName);
            var customer = await db.CanonicalCustomers.FirstOrDefaultAsync(c => c.NormalizedName == normalizedCustomer || c.CustomerName.ToLower() == customerName.ToLower());
            if (customer is null) return Results.Conflict(new { message = $"Customer '{customerName}' was not found for row {row.RowNumber}." });
            var siteCode=$"LOC-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
            db.SiteLocations.Add(new SiteLocation { SiteCode = siteCode, CanonicalCustomerId = customer.Id, PrimaryVendorId = job.VendorId, SiteName = Get("site_name"),
                AddressLine = Get("address"), City = Get("city"), State = Get("state"), PostalCode = Get("postal_code"), SiteType=Get("site_type").Length>0?Get("site_type"):"Commercial",
                TimeZone=Get("timezone").Length>0?Get("timezone"):"America/New_York",SiteContactName=Get("contact_name"),SiteContactPhone=Get("contact_phone") });
        } else if (job.EntityType == "Assets") {
            var customerName=Get("customer_name");var customerNorm=DuplicateMatchingEngine.NormalizeCustomerName(customerName);
            var customer=await db.CanonicalCustomers.FirstOrDefaultAsync(c=>c.NormalizedName==customerNorm||c.CustomerName.ToLower()==customerName.ToLower());
            var siteName=Get("site_name");var siteNameLower=siteName.ToLower();
            var site = customer is null?null:await db.SiteLocations.FirstOrDefaultAsync(s => s.CanonicalCustomerId==customer.Id&&s.SiteName.ToLower()==siteNameLower);
            if (site is null) return Results.Conflict(new { message = $"Site '{siteName}' was not found for row {row.RowNumber}." });
            var sourceCategory = Get("category");
            if (!ApiImportMapping.TryAssetCategory(sourceCategory,out var category)) return Results.BadRequest(new { message = $"Unsupported asset category '{sourceCategory}' on row {row.RowNumber}." });
            var assetTag=Get("asset_tag");if(assetTag.Length==0)assetTag=$"AST-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
            if(await db.AssetEquipment.AnyAsync(a=>a.AssetTag.ToLower()==assetTag.ToLower()))return Results.Conflict(new {message=$"Asset tag '{assetTag}' already exists."});
            db.AssetEquipment.Add(new AssetEquipment { AssetTag = assetTag, SiteLocationId = site.Id, Category = category, Manufacturer = Get("manufacturer"),
                ModelNumber = Get("model_number"), SerialNumber = Get("serial_number"), RefrigerantType=Get("refrigerant_type"),
                InstallDate=ApiImportMapping.TryParseDate(Get("install_date"))??DateOnly.FromDateTime(DateTime.UtcNow),WarrantyEndDate=ApiImportMapping.TryParseDate(Get("warranty_end_date"))??DateOnly.FromDateTime(DateTime.UtcNow).AddYears(1),
                SourceVendorId = job.VendorId,LegacyAssetId=Get("legacy_asset_id") });
        }
        row.IsProcessed = true;
        created++;
    }
    await db.SaveChangesAsync();
    job.Status = ImportJobStatus.Committed;
    job.CompletedAt = DateTime.UtcNow;
    await db.SaveChangesAsync();
    await transaction.CommitAsync();
    await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(db,job.VendorId,job.UploadedByUserId);
    return Results.Ok(new { job.Id, job.JobCode, status = job.Status.ToString(), recordsCreated = created });
}).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapGet("/api/duplicates",async(HttpContext http,HvacDbContext db)=>Results.Ok(await db.DuplicateCandidates.Include(x=>x.ExistingCanonicalCustomer).Where(x=>x.Decision==DuplicateDecision.PendingReview&&(RolePolicies.VendorFilter(http.User)==null||x.CandidateVendorId==RolePolicies.VendorFilter(http.User))).Select(x=>new {x.Id,x.DuplicateCode,x.CandidateName,x.AccountNumber,x.Email,x.Phone,x.ConfidenceScore,x.ConfidenceLevel,x.MatchReason,existingCustomer=x.ExistingCanonicalCustomer!.CustomerName,x.Decision}).ToListAsync())).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapPost("/api/duplicates/{id:int}/decision", async (int id, DuplicateDecisionInput x, HvacDbContext db) => {
    var reviewerId=x.ActingUserId??x.UserId;
    var actor=reviewerId.HasValue?await db.Users.FirstOrDefaultAsync(u=>u.Id==reviewerId&&u.IsActive):null;
    if(actor is null||actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin))return ApiResults.Forbidden();
    var d=await db.DuplicateCandidates.Include(c=>c.ImportJob).Include(c=>c.ImportRow).Include(c=>c.ExistingCanonicalCustomer).FirstOrDefaultAsync(c=>c.Id==id);
    if(d is null)return Results.NotFound();
    if(actor.Role==UserRole.VendorAdmin&&actor.VendorId!=d.CandidateVendorId)return ApiResults.Forbidden();
    if(d.Decision!=DuplicateDecision.PendingReview)return Results.Conflict(new {message="This duplicate candidate has already been reviewed."});
    if(x.Decision==DuplicateDecision.PendingReview)return Results.BadRequest(new {message="Choose a final review decision."});
    var job=d.ImportJob;var row=d.ImportRow;
    if(job is null||row is null)return Results.Conflict(new {message="The candidate is missing its staged import row."});
    var data=VendorImportPipeline.Deserialize(row.MappedDataJson);
    var vendor=await db.Vendors.FindAsync(job.VendorId);
    await using var tx=await db.Database.BeginTransactionAsync();
    if(x.Decision==DuplicateDecision.LinkedToCustomer){await VendorImportPipeline.AcceptAsync(db,d,data,vendor);row.MatchOutcome="ExistingChanged";job.UpdatedRows++;}
    else if(x.Decision==DuplicateDecision.KeepSeparate){await VendorImportPipeline.KeepSeparateAsync(db,d,data,vendor);row.MatchOutcome="New";}
    else if(x.Decision is DuplicateDecision.Skipped or DuplicateDecision.Deferred){row.MatchOutcome=x.Action?.Equals("R",StringComparison.OrdinalIgnoreCase)==true?"ExistingUnchanged":"Skipped";job.SkippedRows++;}
    else return Results.BadRequest(new {message="Unsupported duplicate decision."});
    d.Decision=x.Decision;d.ReviewNotes=x.Notes;d.ReviewedByUserId=actor.Id;d.ReviewedAt=DateTime.UtcNow;row.IsProcessed=true;
    var hasPending=await db.DuplicateCandidates.AnyAsync(c=>c.ImportJobId==job.Id&&c.Decision==DuplicateDecision.PendingReview&&c.Id!=d.Id);
    job.DuplicateRows=await db.DuplicateCandidates.CountAsync(c=>c.ImportJobId==job.Id);
    if(!hasPending)job.Status=job.ErrorRows>0?ImportJobStatus.Mapped:ImportJobStatus.Validated;
    await db.SaveChangesAsync();
    await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(db,job.VendorId,actor.Id);
    await tx.CommitAsync();
    return Results.Ok(new {d.Id,d.Decision,d.ReviewNotes,d.ReviewedAt,matchOutcome=row.MatchOutcome,job.Status,job.UpdatedRows,job.SkippedRows,job.DuplicateRows});
}).RequireAuthorization(RolePolicies.DataOnboarding);
api.MapGet("/api/audit",async(HvacDbContext db)=>Results.Ok(await db.SiteLocationHistories.OrderByDescending(x=>x.EffectiveDate).Take(200).Select(x=>new {x.Id,x.SiteLocationId,x.ChangeType,x.ReasonNotes,x.EffectiveDate,x.ChangedByUserId}).ToListAsync())).RequireAuthorization(RolePolicies.SuperAdmin);
api.MapGet("/api/dashboard/summary",async(HvacDbContext db)=>Results.Ok(new {vendors=await db.Vendors.CountAsync(),customers=await db.CanonicalCustomers.CountAsync(),locations=await db.SiteLocations.CountAsync(),assets=await db.AssetEquipment.CountAsync(),openTickets=await db.ServiceTickets.CountAsync(x=>x.Status==TicketStatus.Open||x.Status==TicketStatus.Assigned||x.Status==TicketStatus.InProgress),slaBreaches=await db.ServiceTickets.CountAsync(x=>x.SLAState==SLAState.Breached),pendingDuplicates=await db.DuplicateCandidates.CountAsync(x=>x.Decision==DuplicateDecision.PendingReview)})).RequireAuthorization(RolePolicies.SuperAdmin);
app.Run();

static object UserDto(User u)=>new {u.Id,email=u.Email,name=$"{u.FirstName} {u.LastName}",u.FirstName,u.LastName,role=u.Role.ToString(),u.VendorId,vendorCode=u.Vendor?.VendorCode,vendorName=u.Vendor?.BrandName,u.CustomerId,customerName=u.Customer?.CustomerName,u.EmployeeCode,u.Specialisation};
static object SessionDto(User u, (string Token, DateTime ExpiresAt) access, IssuedRefreshToken refresh) => new {
    user = UserDto(u), accessToken = access.Token, accessTokenExpiresAt = access.ExpiresAt,
    refreshToken = refresh.Token, refreshTokenExpiresAt = refresh.ExpiresAt };
static object StaffDto(User u, string? vendorName = null, string? vendorCode = null) => new {
    u.Id, u.EmployeeCode, u.FirstName, u.LastName, u.Email, u.PhoneNumber, u.Specialisation,
    role = u.Role.ToString(), u.VendorId, vendorCode = u.Vendor?.VendorCode ?? vendorCode,
    vendorName = u.Vendor?.BrandName ?? vendorName, u.IsActive, u.CreatedAt
};
record LoginRequest(string? Email,string? Password);
record RefreshRequest(string? RefreshToken);
record SignupRequest(string? Name,string? Email,string? Password,string? FirstName = null,string? LastName = null,string? CompanyName = null,string? BillingAddress = null);
record VendorInput(string? VendorCode,string? BrandName,string? Region,string? LegalEntityName,string? PrimaryContactName,string? PrimaryContactEmail,string? PrimaryContactPhone,int ActingUserId,string? AdminFirstName = null,string? AdminLastName = null,string? AdminEmail = null,string? AdminPassword = null);
record CustomerInput(string CanonicalCode,string CustomerName,CustomerType CustomerType,string? PrimaryContactName,string? PrimaryContactEmail,string? PrimaryContactPhone,string? BillingAddress);
record LocationInput(string? SiteCode,int CanonicalCustomerId,int? PrimaryVendorId,string SiteName,string AddressLine,string City,string State,string PostalCode,string? SiteContactName,string? SiteContactPhone,string? AccessInstructions,string? TimeZone,string? OperatingHours,int ActingUserId);
record AssetInput(string AssetTag,int SiteLocationId,AssetCategory Category,string Manufacturer,string? ModelNumber,string? SerialNumber,string? RefrigerantType,DateOnly? InstallDate,DateOnly? WarrantyEndDate,AssetStatus? Status,int? SourceVendorId,int ActingUserId);
record TicketInput(string TicketNumber,int CanonicalCustomerId,int SiteLocationId,int AssetEquipmentId,int? VendorId,string Title,string? Description,TicketPriority Priority,int? RaisedByUserId,int ActingUserId);
record TicketUpdate(int ActingUserId,TicketStatus? Status,TicketPriority? Priority,SLAState? SLAState,int? AssignedTechnicianId,string? ResolutionNotes);
record TicketClaimInput(int CoordinatorId);
record TicketTakeoverInput(int CoordinatorId,string? Reason);
record CommentInput(int AuthorUserId,string CommentText,bool IsInternalOnly);
record DuplicateDecisionInput(DuplicateDecision Decision,string? Notes,int? UserId,int? ActingUserId = null,string? Action = null);
record VendorUpdate(VendorStatus? Status,OnboardingPhase? OnboardingPhase,DateOnly? CutoverDate);
record OnboardingUpdate(bool? IsCompleted,int? CompletedByUserId,string? TaskDescription = null,DateOnly? CutoverDate = null,int? ActingUserId = null);
record TechnicianInput(string? FirstName,string? LastName,string? Email,string? Password,string? PhoneNumber,int VendorId,string? Specialisation,int ActingUserId,string? EmployeeCode = null);
record CoordinatorInput(string? FirstName,string? LastName,string? Email,string? Password,string? PhoneNumber,int VendorId,int ActingUserId);
record ImportUpdate(ImportJobStatus? Status,string? MappingConfigJson,string? BatchDescription);
