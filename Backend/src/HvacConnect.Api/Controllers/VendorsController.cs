using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Acquired contractor (vendor) brands, their admins and two-phase onboarding.</summary>
[Route("api/vendors")]
public sealed class VendorsController(IVendorService vendors, IOnboardingService onboarding) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<VendorListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List() => ToActionResult(await vendors.ListAsync(User));

    [HttpGet("{id:int}")]
    [ProducesResponseType<VendorDetailResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id) => ToActionResult(await vendors.GetAsync(id, User));

    /// <summary>Creates a vendor, its onboarding checklist and its first Vendor Admin login (Super Admin only).</summary>
    [HttpPost]
    [ProducesResponseType<VendorCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(VendorCreateRequest request) => ToActionResult(await vendors.CreateAsync(request));

    [HttpPatch("{id:int}"), Authorize(Policy = RolePolicies.SuperAdmin)]
    [ProducesResponseType<VendorResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Update(int id, VendorUpdateRequest request) => ToActionResult(await vendors.UpdateAsync(id, request));

    [HttpPost("{id:int}/admins")]
    [ProducesResponseType<StaffResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> CreateAdmin(int id, VendorAdminCreateRequest request) => ToActionResult(await vendors.CreateVendorAdminAsync(id, request));

    [HttpPost("{id:int}/onboarding")]
    [ProducesResponseType<OnboardingItemResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddChecklistItem(int id, ChecklistCreateRequest request) => ToActionResult(await onboarding.AddItemAsync(id, request));

    [HttpPost("{id:int}/onboarding/approve-phase1")]
    [ProducesResponseType<Phase1ApprovalResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ApprovePhase1(int id, ActingUserRequest request) => ToActionResult(await onboarding.ApprovePhase1Async(id, request));

    [HttpPost("{id:int}/onboarding/complete")]
    [ProducesResponseType<VendorResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> CompleteOnboarding(int id, ActingUserRequest request) => ToActionResult(await onboarding.CompleteAsync(id, request));
}
