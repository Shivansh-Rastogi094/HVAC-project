using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Service coordinators (dispatchers).</summary>
[Route("api/coordinators")]
public sealed class CoordinatorsController(IStaffService staff) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CoordinatorListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId, [FromQuery] int? vendorId) =>
        ToActionResult(await staff.ListCoordinatorsAsync(actingUserId, vendorId));

    /// <summary>Creates a coordinator. Service Coordinators cannot create other coordinators.</summary>
    [HttpPost, Authorize(Policy = RolePolicies.StaffManagement)]
    [ProducesResponseType<StaffResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CoordinatorCreateRequest request) => ToActionResult(await staff.CreateCoordinatorAsync(request));
}
