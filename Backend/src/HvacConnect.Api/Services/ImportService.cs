using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Imports;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.ConsoleApp;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>
/// Vendor data import wizard: upload (stage rows) → map columns → validate (row rules + duplicate detection) → commit.
/// </summary>
public sealed class ImportService(IUnitOfWork uow) : IImportService
{
    private const long MaxUploadBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, string[]> RequiredFields = new()
    {
        ["Customers"] = ["customer_name"],
        ["Sites"] = ["customer_name", "site_name", "address", "city", "state", "postal_code"],
        ["Assets"] = ["customer_name", "site_name", "manufacturer"]
    };

    public async Task<ServiceResult<IReadOnlyList<ImportJobListItemResponse>>> ListAsync(ClaimsPrincipal caller)
    {
        var vendorFilter = RolePolicies.VendorFilter(caller);
        var jobs = await uow.ImportJobs.Include(x => x.Vendor).Where(x => vendorFilter == null || x.VendorId == vendorFilter)
            .OrderByDescending(x => x.CreatedAt).Select(x => new ImportJobListItemResponse
            {
                Id = x.Id, JobCode = x.JobCode, EntityType = x.EntityType, Status = x.Status, OriginalFileName = x.OriginalFileName,
                TotalRows = x.TotalRows, ValidRows = x.ValidRows, WarningRows = x.WarningRows, ErrorRows = x.ErrorRows,
                DuplicateRows = x.DuplicateRows, CreatedAt = x.CreatedAt, VendorName = x.Vendor!.BrandName
            }).ToListAsync();
        return ServiceResult<IReadOnlyList<ImportJobListItemResponse>>.Ok(jobs);
    }

    /// <summary>Server-paginated job list for the "Recent Ingestion Jobs" table, so the whole history doesn't have to load at once.</summary>
    public async Task<ServiceResult<PagedResponse<ImportJobListItemResponse>>> ListPagedAsync(ClaimsPrincipal caller, int page, int pageSize)
    {
        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);

        var vendorFilter = RolePolicies.VendorFilter(caller);
        var query = uow.ImportJobs.Include(x => x.Vendor).Where(x => vendorFilter == null || x.VendorId == vendorFilter)
            .OrderByDescending(x => x.CreatedAt);

        var totalItems = await query.CountAsync();
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalItems / (double)pageSize));
        page = Math.Min(page, totalPages);

        var jobs = await query.Skip((page - 1) * pageSize).Take(pageSize).Select(x => new ImportJobListItemResponse
        {
            Id = x.Id, JobCode = x.JobCode, EntityType = x.EntityType, Status = x.Status, OriginalFileName = x.OriginalFileName,
            TotalRows = x.TotalRows, ValidRows = x.ValidRows, WarningRows = x.WarningRows, ErrorRows = x.ErrorRows,
            DuplicateRows = x.DuplicateRows, CreatedAt = x.CreatedAt, VendorName = x.Vendor!.BrandName
        }).ToListAsync();

        return ServiceResult<PagedResponse<ImportJobListItemResponse>>.Ok(new PagedResponse<ImportJobListItemResponse>
        {
            Items = jobs, Page = page, PageSize = pageSize, TotalItems = totalItems, TotalPages = totalPages
        });
    }

    public async Task<ServiceResult<ImportUploadedResponse>> UploadAsync(ImportUploadRequest form)
    {
        var file = form.File;
        if (file is null || file.Length == 0 || file.Length > MaxUploadBytes) return ServiceError.BadRequest("Select a non-empty import file up to 10 MB.");
        var extension = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (extension is not ".csv" and not ".xlsx") return ServiceError.BadRequest("Only CSV and XLSX imports are supported.");
        if (!int.TryParse(form.VendorId, out var vendorId) || !int.TryParse(form.UploadedByUserId, out var userId))
            return ServiceError.BadRequest("A valid vendor and signed-in user are required.");
        var actor = await uow.Users.GetActiveAsync(userId);
        var vendor = await uow.Vendors.FirstOrDefaultAsync(v => v.Id == vendorId && v.IsActive);
        if (actor is null || vendor is null || actor.Role == UserRole.VendorAdmin && actor.VendorId != vendorId || actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin))
            return ServiceError.Forbidden();
        var requestedType = form.EntityType ?? "";
        if (requestedType is not ("Customers" or "Sites" or "Locations" or "Assets")) return ServiceError.BadRequest("Entity type must be Customers, Sites, or Assets.");

        var tempPath = Path.Combine(Path.GetTempPath(), $"hvac-import-{Guid.NewGuid():N}{extension}");
        try
        {
            await using (var output = File.Create(tempPath)) await file.CopyToAsync(output);
            var rows = await ImportFileReader.ReadAsync(tempPath);
            await using var input = File.OpenRead(tempPath);
            var hash = Convert.ToHexString(await SHA256.HashDataAsync(input));
            var job = new ImportJob
            {
                JobCode = $"IMP-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}", VendorId = vendorId,
                EntityType = ImportFieldMapping.EntityType(requestedType), BatchDescription = form.BatchDescription ?? "",
                OriginalFileName = Path.GetFileName(file.FileName), FileSizeBytes = file.Length, FileHash = hash,
                UploadedByUserId = userId, TotalRows = rows.Count, ValidRows = rows.Count, Status = ImportJobStatus.Uploaded
            };
            uow.ImportJobs.Add(job);
            await uow.SaveChangesAsync();
            for (var i = 0; i < rows.Count; i++)
                uow.ImportRows.Add(new ImportRow { ImportJobId = job.Id, RowNumber = i + 2, RawDataJson = JsonSerializer.Serialize(rows[i]), ValidationStatus = "Valid" });
            await uow.SaveChangesAsync();
            return ServiceResult<ImportUploadedResponse>.Created($"/api/imports/{job.Id}", new ImportUploadedResponse
            {
                Id = job.Id, JobCode = job.JobCode, TotalRows = job.TotalRows, Status = job.Status,
                Headers = rows.FirstOrDefault()?.Keys.ToArray() ?? [], Sample = rows.FirstOrDefault()
            });
        }
        catch (InvalidDataException ex) { return ServiceError.BadRequest(ex.Message); }
        catch (Exception ex) { return ServiceError.BadRequest($"Unable to parse import file: {ex.Message}"); }
        finally { if (File.Exists(tempPath)) File.Delete(tempPath); }
    }

    public async Task<ServiceResult<object>> UpdateAsync(int id, ImportUpdateRequest x, ClaimsPrincipal caller)
    {
        var job = await uow.ImportJobs.FindAsync(id);
        if (job is null) return ServiceError.NotFound();
        if (!RolePolicies.CanAccessVendor(caller, job.VendorId)) return ServiceError.Forbidden();
        if (x.MappingConfigJson is not null) job.MappingConfigJson = x.MappingConfigJson;
        if (x.BatchDescription is not null) job.BatchDescription = x.BatchDescription;
        if (x.Status == ImportJobStatus.Validated)
        {
            var validation = await ValidateAsync(job);
            return validation.Succeeded ? ServiceResult<object>.Ok(validation.Value!) : validation.Error!;
        }
        if (x.Status.HasValue) job.Status = x.Status.Value;
        await uow.SaveChangesAsync();
        return ServiceResult<object>.Ok(new ImportJobUpdatedResponse { Id = job.Id, JobCode = job.JobCode, Status = job.Status, MappingConfigJson = job.MappingConfigJson });
    }

    /// <summary>Applies the column mapping to every staged row, checks field rules and flags likely duplicates.</summary>
    private async Task<ServiceResult<ImportValidationResponse>> ValidateAsync(ImportJob job)
    {
        if (job.Status == ImportJobStatus.Committed || await uow.DuplicateCandidates.AnyAsync(c => c.ImportJobId == job.Id && c.Decision != DuplicateDecision.PendingReview))
            return ServiceError.Conflict("This import has already been committed or duplicate decisions have started; create a new import to validate changed data.");
        var rows = await uow.ImportRows.Where(r => r.ImportJobId == job.Id).OrderBy(r => r.RowNumber).ToListAsync();
        // Re-validation starts from a clean slate of pending duplicate candidates.
        var pending = await uow.DuplicateCandidates.Where(c => c.ImportJobId == job.Id && c.Decision == DuplicateDecision.PendingReview).ToListAsync();
        uow.DuplicateCandidates.RemoveRange(pending);
        if (pending.Count > 0) await uow.SaveChangesAsync();
        var required = RequiredFields.GetValueOrDefault(job.EntityType, []);

        var errors = 0; var warnings = 0; var duplicateCount = 0;
        var issues = new List<ImportIssueResponse>();
        foreach (var row in rows)
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, string>>(row.RawDataJson) ?? new();
            var fields = ImportFieldMapping.ReadMappings(job.MappingConfigJson, raw.Keys);
            var mapped = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var mapping in fields) if (raw.TryGetValue(mapping.Key, out var value)) mapped[mapping.Value] = value?.Trim() ?? "";
            var rowIssues = new List<string>();
            foreach (var field in required)
                if (!mapped.TryGetValue(field, out var value) || string.IsNullOrWhiteSpace(value)) rowIssues.Add($"{field} is required.");

            var row_ = new MappedRow(mapped);
            var name = job.EntityType switch { "Customers" => row_.Get("customer_name"), "Sites" => row_.Get("site_name"), _ => row_.Get("asset_tag") };
            row.NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(name);
            if (rowIssues.Count == 0)
            {
                if (job.EntityType == "Customers") await ValidateCustomerRowAsync(job, row, row_, name, rowIssues);
                else if (job.EntityType == "Sites") await ValidateSiteRowAsync(job, row, row_, name, rowIssues);
                else if (job.EntityType == "Assets") await ValidateAssetRowAsync(job, row, row_, rowIssues);
            }
            var hasDuplicate = await uow.DuplicateCandidates.AnyAsync(c => c.ImportRowId == row.Id && c.Decision == DuplicateDecision.PendingReview);
            row.MappedDataJson = JsonSerializer.Serialize(mapped);
            row.ValidationIssuesJson = JsonSerializer.Serialize(rowIssues.Select(message => new { rowNumber = row.RowNumber, message }));
            row.ValidationStatus = rowIssues.Count > 0 ? "Error" : hasDuplicate ? "Warning" : "Valid";
            if (rowIssues.Count > 0) { errors++; issues.AddRange(rowIssues.Select(message => new ImportIssueResponse(row.RowNumber, message))); }
            if (hasDuplicate) { warnings++; duplicateCount++; }
        }
        job.TotalRows = rows.Count;
        job.ErrorRows = errors; job.ValidRows = rows.Count(r => r.ValidationStatus == "Valid"); job.WarningRows = warnings; job.DuplicateRows = duplicateCount;
        job.Status = errors > 0 ? ImportJobStatus.Mapped : duplicateCount > 0 ? ImportJobStatus.DuplicateReview : ImportJobStatus.Validated;
        job.CurrentStage = 3;
        await uow.SaveChangesAsync();
        if (errors == 0) await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(uow.Context, job.VendorId, job.UploadedByUserId);
        return ServiceResult<ImportValidationResponse>.Ok(new ImportValidationResponse
        {
            Id = job.Id, JobCode = job.JobCode, Status = job.Status, TotalRows = job.TotalRows, ValidRows = job.ValidRows,
            ErrorRows = job.ErrorRows, WarningRows = job.WarningRows, DuplicateRows = job.DuplicateRows, Issues = issues
        });
    }

    private async Task ValidateCustomerRowAsync(ImportJob job, ImportRow row, MappedRow r, string name, List<string> rowIssues)
    {
        if (!InputValidator.ValidateOrganizationName(name, "Customer name", 2, 200).isValid) rowIssues.Add("Customer name must be 2–200 characters and contain a letter.");
        if (r.Get("email").Length > 0 && !InputValidator.ValidateEmail(r.Get("email")).isValid) rowIssues.Add("Contact email is invalid.");
        if (r.Get("phone").Length > 0 && !InputValidator.ValidatePhone(r.Get("phone")).isValid) rowIssues.Add("Contact phone is invalid.");
        if (!InputValidator.ValidateContactName(r.Get("contact_name"), "Primary contact name", required: false).isValid) rowIssues.Add("Primary contact name is invalid.");
        if (!InputValidator.ValidateOptionalText(r.Get("billing_address"), "Billing address", 255).isValid) rowIssues.Add("Billing address cannot exceed 255 characters.");
        if (r.Get("customer_type").Length > 0 && !Enum.TryParse<CustomerType>(r.Get("customer_type"), true, out _)) rowIssues.Add("Customer type is unsupported.");
        if (rowIssues.Count > 0) return;

        var accountNumber = r.Get("account_number");
        if (accountNumber.Length > 0)
        {
            var existingAccount = await uow.BrandCustomerAccounts.Include(a => a.CanonicalCustomer)
                .FirstOrDefaultAsync(a => a.VendorId == job.VendorId && a.LocalAccountNumber == accountNumber);
            if (existingAccount?.CanonicalCustomer is not null)
                await ImportFieldMapping.AddDuplicateCandidate(uow, job, row, existingAccount.CanonicalCustomerId, "Customers", name, r.Get("email"), r.Get("phone"),
                    accountNumber, r.Get("billing_address"), (100, DuplicateConfidenceLevel.High, "Vendor local account number already exists."));
        }
        var existing = await uow.CanonicalCustomers.OrderBy(c => c.Id).ToListAsync();
        var match = existing.Select(c => new { Customer = c, Result = DuplicateMatchingEngine.EvaluateMatch(name, r.Get("email"), r.Get("phone"), c.CustomerName, c.PrimaryContactEmail, c.PrimaryContactPhone) })
            .FirstOrDefault(x => x.Result.HasValue);
        if (match is not null)
            await ImportFieldMapping.AddDuplicateCandidate(uow, job, row, match.Customer.Id, "Customers", name, r.Get("email"), r.Get("phone"),
                r.Get("account_number"), r.Get("billing_address"), match.Result!.Value);
    }

    private async Task ValidateSiteRowAsync(ImportJob job, ImportRow row, MappedRow r, string name, List<string> rowIssues)
    {
        var customer = await FindCustomerAsync(r.Get("customer_name"));
        if (customer is null) { rowIssues.Add("Customer was not found in the customer registry."); return; }
        if (r.Get("site_name").Length is < 2 or > 100) rowIssues.Add("Site name must be 2–100 characters.");
        if (r.Get("address").Length is < 5 or > 200) rowIssues.Add("Address must be 5–200 characters.");
        if (r.Get("city").Length is < 2 or > 75) rowIssues.Add("City must be 2–75 characters.");
        if (!InputValidator.ValidateStateCode(r.Get("state")).isValid) rowIssues.Add("State must be a two-letter code.");
        if (!InputValidator.ValidatePostalCode(r.Get("postal_code")).isValid) rowIssues.Add("Postal code is invalid.");
        if (!InputValidator.ValidateContactName(r.Get("contact_name"), "Site contact name", required: false).isValid) rowIssues.Add("Site contact name is invalid.");
        if (r.Get("contact_phone").Length > 0 && !InputValidator.ValidatePhone(r.Get("contact_phone")).isValid) rowIssues.Add("Site contact phone is invalid.");
        if (rowIssues.Count > 0) return;

        var siteNameLower = r.Get("site_name").ToLower();
        var addressLower = r.Get("address").ToLower();
        var existingSite = await uow.SiteLocations.FirstOrDefaultAsync(s => s.CanonicalCustomerId == customer.Id && s.SiteName.ToLower() == siteNameLower && s.AddressLine.ToLower() == addressLower);
        if (existingSite is not null)
            await ImportFieldMapping.AddDuplicateCandidate(uow, job, row, customer.Id, "Sites", name, r.Get("email"), r.Get("contact_phone"), null,
                r.Get("address"), (90, DuplicateConfidenceLevel.High, "Matching site name and street address"));
    }

    private async Task ValidateAssetRowAsync(ImportJob job, ImportRow row, MappedRow r, List<string> rowIssues)
    {
        var customer = await FindCustomerAsync(r.Get("customer_name"));
        var siteNameLower = r.Get("site_name").ToLower();
        var site = customer is null ? null : await uow.SiteLocations.FirstOrDefaultAsync(s => s.CanonicalCustomerId == customer.Id && s.SiteName.ToLower() == siteNameLower);
        if (site is null) rowIssues.Add("Site was not found under the selected customer.");
        if (r.Get("manufacturer").Length is < 2 or > 100) rowIssues.Add("Manufacturer must be 2–100 characters.");
        if (r.Get("asset_tag").Length > 0 && !InputValidator.ValidateAssetTag(r.Get("asset_tag")).isValid) rowIssues.Add("Asset tag is invalid.");
        if (!InputValidator.ValidateOptionalText(r.Get("model_number"), "Model number", 100).isValid || !InputValidator.ValidateOptionalText(r.Get("serial_number"), "Serial number", 100).isValid ||
            !InputValidator.ValidateOptionalText(r.Get("refrigerant_type"), "Refrigerant type", 30).isValid) rowIssues.Add("Equipment fields exceed their allowed lengths.");
        if (r.Get("category").Length > 0 && !ImportFieldMapping.TryAssetCategory(r.Get("category"), out _)) rowIssues.Add("Equipment category is unsupported.");
        if (rowIssues.Count > 0 || site is null) return;

        var assetTag = r.Get("asset_tag");
        var serial = r.Get("serial_number");
        var assetTagLower = assetTag.ToLower();
        var asset = await uow.AssetEquipment.FirstOrDefaultAsync(a => a.SiteLocationId == site.Id &&
            ((assetTag.Length > 0 && a.AssetTag.ToLower() == assetTagLower) || (serial.Length > 0 && a.SerialNumber == serial)));
        if (asset is not null)
            await ImportFieldMapping.AddDuplicateCandidate(uow, job, row, site.CanonicalCustomerId, "Assets", assetTag.Length > 0 ? assetTag : r.Get("manufacturer"),
                null, null, null, null, (90, DuplicateConfidenceLevel.High, "Matching asset tag or serial number"));
    }

    public async Task<ServiceResult<ImportCommittedResponse>> CommitAsync(int id, ClaimsPrincipal caller)
    {
        var job = await uow.ImportJobs.Include(j => j.Rows).Include(j => j.Vendor).FirstOrDefaultAsync(j => j.Id == id);
        if (job is null) return ServiceError.NotFound();
        if (!RolePolicies.CanAccessVendor(caller, job.VendorId)) return ServiceError.Forbidden();
        if (job.Status != ImportJobStatus.Validated || job.ErrorRows > 0) return ServiceError.Conflict("Validate the import and resolve all row errors before committing.");

        var created = 0;
        await using var transaction = await uow.BeginTransactionAsync();
        foreach (var row in job.Rows.Where(r => !r.IsProcessed))
        {
            var r = new MappedRow(JsonSerializer.Deserialize<Dictionary<string, string>>(row.MappedDataJson ?? "{}") ?? new(StringComparer.OrdinalIgnoreCase));
            if (job.EntityType == "Customers") await CommitCustomerRowAsync(job, row, r);
            else if (job.EntityType is "Sites" or "Locations")
            {
                var customerName = r.Get("customer_name");
                var customer = await FindCustomerAsync(customerName);
                if (customer is null) return ServiceError.Conflict($"Customer '{customerName}' was not found for row {row.RowNumber}.");
                uow.SiteLocations.Add(new SiteLocation
                {
                    SiteCode = $"LOC-{Guid.NewGuid():N}"[..12].ToUpperInvariant(), CanonicalCustomerId = customer.Id, PrimaryVendorId = job.VendorId,
                    SiteName = r.Get("site_name"), AddressLine = r.Get("address"), City = r.Get("city"), State = r.Get("state"), PostalCode = r.Get("postal_code"),
                    SiteType = r.Get("site_type").Length > 0 ? r.Get("site_type") : "Commercial",
                    TimeZone = r.Get("timezone").Length > 0 ? r.Get("timezone") : "America/New_York",
                    SiteContactName = r.Get("contact_name"), SiteContactPhone = r.Get("contact_phone")
                });
            }
            else if (job.EntityType == "Assets")
            {
                var customer = await FindCustomerAsync(r.Get("customer_name"));
                var siteName = r.Get("site_name");
                var siteNameLower = siteName.ToLower();
                var site = customer is null ? null : await uow.SiteLocations.FirstOrDefaultAsync(s => s.CanonicalCustomerId == customer.Id && s.SiteName.ToLower() == siteNameLower);
                if (site is null) return ServiceError.Conflict($"Site '{siteName}' was not found for row {row.RowNumber}.");
                var sourceCategory = r.Get("category");
                if (!ImportFieldMapping.TryAssetCategory(sourceCategory, out var category)) return ServiceError.BadRequest($"Unsupported asset category '{sourceCategory}' on row {row.RowNumber}.");
                var assetTag = r.Get("asset_tag");
                if (assetTag.Length == 0) assetTag = $"AST-{Guid.NewGuid():N}"[..12].ToUpperInvariant();
                if (await uow.AssetEquipment.AnyAsync(a => a.AssetTag.ToLower() == assetTag.ToLower())) return ServiceError.Conflict($"Asset tag '{assetTag}' already exists.");
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                uow.AssetEquipment.Add(new AssetEquipment
                {
                    AssetTag = assetTag, SiteLocationId = site.Id, Category = category, Manufacturer = r.Get("manufacturer"),
                    ModelNumber = r.Get("model_number"), SerialNumber = r.Get("serial_number"), RefrigerantType = r.Get("refrigerant_type"),
                    InstallDate = ImportFieldMapping.TryParseDate(r.Get("install_date")) ?? today,
                    WarrantyEndDate = ImportFieldMapping.TryParseDate(r.Get("warranty_end_date")) ?? today.AddYears(1),
                    SourceVendorId = job.VendorId, LegacyAssetId = r.Optional("legacy_asset_id")
                });
            }
            row.IsProcessed = true;
            created++;
        }
        await uow.SaveChangesAsync();
        job.Status = ImportJobStatus.Committed;
        job.CompletedAt = DateTime.UtcNow;
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        await VendorOnboardingChecklistService.RefreshAutomaticMilestonesAsync(uow.Context, job.VendorId, job.UploadedByUserId);
        return ServiceResult<ImportCommittedResponse>.Ok(new ImportCommittedResponse(job.Id, job.JobCode, job.Status.ToString(), created));
    }

    private async Task CommitCustomerRowAsync(ImportJob job, ImportRow row, MappedRow r)
    {
        // Mapped rows use the canonical field names (see ImportFieldMapping); this previously read "customerName",
        // which never exists, so every imported customer was saved with a blank name.
        var name = r.Get("customer_name");
        var customer = new CanonicalCustomer
        {
            CanonicalCode = $"CUST-{Guid.NewGuid():N}"[..13].ToUpperInvariant(), CustomerName = name, NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(name),
            CustomerType = Enum.TryParse<CustomerType>(r.Get("customer_type"), true, out var customerType) ? customerType : CustomerType.Commercial,
            PrimaryContactName = r.Optional("contact_name"), PrimaryContactEmail = r.Optional("email"),
            PrimaryContactPhone = r.Optional("phone"), BillingAddress = r.Optional("billing_address")
        };
        uow.CanonicalCustomers.Add(customer);
        await uow.SaveChangesAsync();
        var accountNumber = r.Get("account_number");
        if (accountNumber.Length > 0)
        {
            var account = await uow.BrandCustomerAccounts.FirstOrDefaultAsync(a => a.VendorId == job.VendorId && a.LocalAccountNumber == accountNumber);
            if (account is null)
                uow.BrandCustomerAccounts.Add(new BrandCustomerAccount
                {
                    CanonicalCustomerId = customer.Id, VendorId = job.VendorId, LocalAccountNumber = accountNumber, LocalCustomerName = name,
                    ContactEmail = customer.PrimaryContactEmail, ContactPhone = customer.PrimaryContactPhone, BillingAddress = customer.BillingAddress,
                    SourceSystem = job.Vendor?.BrandName, FirstImportJobId = job.Id, LastImportJobId = job.Id
                });
            else
            {
                account.CanonicalCustomerId = customer.Id; account.LocalCustomerName = name; account.ContactEmail = customer.PrimaryContactEmail;
                account.ContactPhone = customer.PrimaryContactPhone; account.BillingAddress = customer.BillingAddress; account.LastImportJobId = job.Id;
            }
        }
        row.ResolvedCanonicalCustomerId = customer.Id;
    }

    /// <summary>Customer by normalised or case-insensitive exact name.</summary>
    private Task<CanonicalCustomer?> FindCustomerAsync(string customerName)
    {
        var normalized = DuplicateMatchingEngine.NormalizeCustomerName(customerName);
        var lower = customerName.ToLower();
        return uow.CanonicalCustomers.FirstOrDefaultAsync(c => c.NormalizedName == normalized || c.CustomerName.ToLower() == lower);
    }

    /// <summary>One import row after column mapping.</summary>
    private sealed class MappedRow(Dictionary<string, string> values)
    {
        public string Get(string key) => values.TryGetValue(key, out var value) ? value?.Trim() ?? "" : "";
        public string? Optional(string key) => Get(key) is { Length: > 0 } value ? value : null;
    }
}
