using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Customer sites / facility locations.</summary>
[Route("api/locations")]
public sealed class LocationsController(ILocationService locations) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<LocationListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId) => ToActionResult(await locations.ListAsync(actingUserId));

    /// <summary>Adds a site. End users always add to their own company; the PIN must be a valid 6-digit Indian PIN code.</summary>
    [HttpPost]
    [ProducesResponseType<LocationResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(LocationCreateRequest request) => ToActionResult(await locations.CreateAsync(request));
}
