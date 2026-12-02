using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Field technicians. Vendor staff only see and add technicians for their own vendor.</summary>
[Route("api/technicians")]
public sealed class TechniciansController(IStaffService staff) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TechnicianListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId, [FromQuery] int? vendorId) =>
        ToActionResult(await staff.ListTechniciansAsync(actingUserId, vendorId));

    [HttpPost]
    [ProducesResponseType<StaffResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(TechnicianCreateRequest request) => ToActionResult(await staff.CreateTechnicianAsync(request));

    [HttpPatch("{id:int}/availability")]
    [ProducesResponseType<TechnicianAvailabilityResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateAvailability(int id, TechnicianAvailabilityRequest request) =>
        ToActionResult(await staff.UpdateAvailabilityAsync(id, request));

    /// <summary>A technician's open jobs, ordered by resolution deadline.</summary>
    [HttpGet("{id:int}/schedule")]
    [ProducesResponseType<TechnicianScheduleResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Schedule(int id, [FromQuery, BindRequired] int actingUserId) => ToActionResult(await staff.GetScheduleAsync(id, actingUserId));
}
