using HvacConnect.Api.Models;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Vendor data import wizard. Super Admins, and Vendor Admins for their own vendor.</summary>
[Route("api/imports")]
[Authorize(Policy = RolePolicies.DataOnboarding)]
public sealed class ImportsController(IImportService imports) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<ImportJobListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() => ToActionResult(await imports.ListAsync(User));

    /// <summary>Server-paginated job list, for pages that only need to show one page of ingestion history at a time.</summary>
    [HttpGet("paged")]
    [ProducesResponseType<PagedResponse<ImportJobListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPaged([FromQuery] int page = 1, [FromQuery] int pageSize = 5) =>
        ToActionResult(await imports.ListPagedAsync(User, page, pageSize));

    /// <summary>Uploads a CSV/XLSX file (max 10 MB) and stages its rows as a new import job.</summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType<ImportUploadedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Upload([FromForm] ImportUploadRequest request) => ToActionResult(await imports.UploadAsync(request));

    /// <summary>Saves the column mapping, or validates the job when status = Validated (returns a validation summary).</summary>
    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, ImportUpdateRequest request) => ToActionResult(await imports.UpdateAsync(id, request, User));

    /// <summary>Writes a validated job's rows into the customer / site / asset registry.</summary>
    [HttpPost("{id:int}/commit")]
    [ProducesResponseType<ImportCommittedResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Commit(int id) => ToActionResult(await imports.CommitAsync(id, User));
}
