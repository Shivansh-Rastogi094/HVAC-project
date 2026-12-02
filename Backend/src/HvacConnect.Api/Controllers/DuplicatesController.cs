using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Duplicate review queue for imported records.</summary>
[Route("api/duplicates")]
[Authorize(Policy = RolePolicies.DataOnboarding)]
public sealed class DuplicatesController(IDuplicateService duplicates) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<DuplicateCandidateResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListPending() => ToActionResult(await duplicates.ListPendingAsync(User));

    /// <summary>Links the row to the existing record, keeps it separate, or skips it.</summary>
    [HttpPost("{id:int}/decision")]
    [ProducesResponseType<DuplicateDecisionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Decide(int id, DuplicateDecisionRequest request) => ToActionResult(await duplicates.DecideAsync(id, request));
}
