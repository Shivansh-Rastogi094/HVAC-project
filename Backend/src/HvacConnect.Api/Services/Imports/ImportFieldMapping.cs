using System.Text.Json;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services.Imports;

/// <summary>
/// Maps vendor spreadsheet headers onto canonical import fields (with common aliases) and records duplicate candidates.
/// </summary>
public static class ImportFieldMapping
{
    private static readonly Dictionary<string, string[]> Aliases = new(StringComparer.OrdinalIgnoreCase)
    {
        ["customer_name"] = ["customer", "customer name", "client", "company", "company name", "account name", "organization", "business name"],
        ["account_number"] = ["account number", "account no", "account id", "customer number", "customer id", "customer code", "legacy id"],
        ["customer_type"] = ["customer type", "business type", "industry"],
        ["contact_name"] = ["contact name", "primary contact", "primary contact name", "contact person", "contact person name"],
        ["email"] = ["email", "email address", "contact email", "primary email"],
        ["phone"] = ["phone", "telephone", "contact phone", "phone number"],
        ["billing_address"] = ["billing address", "address", "street address", "address line"],
        ["site_name"] = ["site name", "site", "location name", "location", "facility", "facility name", "store name", "building name"],
        ["address"] = ["street", "street address", "address line", "site address"],
        ["city"] = ["city", "town"], ["state"] = ["state", "province"],
        ["postal_code"] = ["postal code", "zip", "zip code", "postcode"],
        ["site_type"] = ["site type", "location type", "facility type"], ["timezone"] = ["timezone", "time zone"],
        ["contact_phone"] = ["site phone", "contact phone", "phone"],
        ["asset_tag"] = ["asset tag", "asset number", "asset id", "equipment id", "equipment number", "tag"],
        ["legacy_asset_id"] = ["legacy asset id", "legacy id", "equipment code"],
        ["category"] = ["category", "equipment type", "asset type", "type"],
        ["manufacturer"] = ["manufacturer", "make", "oem", "brand"],
        ["model_number"] = ["model", "model number", "model no"],
        ["serial_number"] = ["serial", "serial number", "serial no"],
        ["refrigerant_type"] = ["refrigerant", "refrigerant type"],
        ["install_date"] = ["install date", "installation date"],
        ["warranty_end_date"] = ["warranty end", "warranty end date", "warranty expiration"]
    };

    public static string EntityType(string? input) => input?.Trim().ToLowerInvariant() switch
    { "site" or "sites" or "location" or "locations" => "Sites", "asset" or "assets" or "equipment" => "Assets", _ => "Customers" };

    public static string FieldName(string? input)
    {
        if (string.IsNullOrWhiteSpace(input)) return "";
        var normalized = Normalize(input);

        // Exact key matches first, across every field, before falling back to fuzzy
        // alias-text matching. Without this, a key whose alias list happens to contain
        // another key's exact name (e.g. "billing_address" listing the bare word
        // "address" as one of its synonyms) would silently steal an unambiguous match —
        // which is exactly what was mapping every Sites "Address" column into
        // billing_address instead of address, failing every row's required-field check.
        foreach (var item in Aliases)
            if (Normalize(item.Key) == normalized) return item.Key;

        foreach (var item in Aliases)
            if (item.Value.Any(a => Normalize(a) == normalized)) return item.Key;

        return normalized;
    }

    public static Dictionary<string, string> ReadMappings(string? config, IEnumerable<string> headers)
    {
        var mappings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(config))
        {
            using var doc = JsonDocument.Parse(config);
            if (doc.RootElement.TryGetProperty("fields", out var fields) && fields.ValueKind == JsonValueKind.Object)
                foreach (var field in fields.EnumerateObject())
                    if (!string.IsNullOrWhiteSpace(field.Value.GetString())) mappings[field.Name] = FieldName(field.Value.GetString());
        }
        if (mappings.Count > 0) return mappings;
        foreach (var header in headers)
        {
            var field = FieldName(header);
            if (Aliases.ContainsKey(field)) mappings[header] = field;
        }
        return mappings;
    }

    public static async Task AddDuplicateCandidate(IUnitOfWork db, ImportJob job, ImportRow row, int customerId, string entityType,
        string candidateName, string? email, string? phone, string? accountNumber, string? address,
        (short score, DuplicateConfidenceLevel level, string reason) match)
    {
        if (await db.DuplicateCandidates.AnyAsync(c => c.ImportRowId == row.Id && c.Decision == DuplicateDecision.PendingReview)) return;
        db.DuplicateCandidates.Add(new DuplicateCandidate { DuplicateCode = $"DUP-{Guid.NewGuid():N}"[..12].ToUpperInvariant(),
            ImportJobId = job.Id, ImportRowId = row.Id, EntityType = entityType, CandidateVendorId = job.VendorId,
            CandidateName = candidateName, Email = email, Phone = phone, AccountNumber = accountNumber, Address = address,
            ExistingCanonicalCustomerId = customerId, ConfidenceScore = match.score, ConfidenceLevel = match.level, MatchReason = match.reason });
        await db.SaveChangesAsync();
    }

    public static bool TryAssetCategory(string value, out AssetCategory category)
    {
        var normalized = new string(value.Where(char.IsLetterOrDigit).ToArray());
        if (normalized.Equals("WalkInCooler", StringComparison.OrdinalIgnoreCase)) normalized = nameof(AssetCategory.WalkInCoolerFreezer);
        if (normalized.Equals("Rooftop", StringComparison.OrdinalIgnoreCase)) normalized = nameof(AssetCategory.RooftopUnit);
        return Enum.TryParse(normalized, true, out category) && Enum.IsDefined(category);
    }

    public static DateOnly? TryParseDate(string value) => DateOnly.TryParse(value, out var date) ? date : null;

    private static string Normalize(string value) => new(value.Trim().Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant).ToArray());
}
