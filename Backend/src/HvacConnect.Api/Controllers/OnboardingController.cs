using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Vendor onboarding checklist items.</summary>
[Route("api/onboarding")]
public sealed class OnboardingController(IOnboardingService onboarding) : ApiControllerBase
{
    [HttpGet, Authorize(Policy = RolePolicies.DataOnboarding)]
    [ProducesResponseType<IReadOnlyList<OnboardingListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() => ToActionResult(await onboarding.ListAsync(User));

    [HttpPatch("{id:int}")]
    [ProducesResponseType<OnboardingItemResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, OnboardingUpdateRequest request) => ToActionResult(await onboarding.UpdateItemAsync(id, request));

    /// <summary>Removes a pending custom checklist item (Super Admin only).</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id, [FromQuery, BindRequired] int actingUserId) => ToActionResult(await onboarding.DeleteItemAsync(id, actingUserId));
}
