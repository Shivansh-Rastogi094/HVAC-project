using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Super Admin reporting: site audit trail and dashboard counters.</summary>
[Route("api")]
[Authorize(Policy = RolePolicies.SuperAdmin)]
public sealed class ReportingController(IReportingService reporting) : ApiControllerBase
{
    /// <summary>The 200 most recent site-location changes.</summary>
    [HttpGet("audit")]
    [ProducesResponseType<IReadOnlyList<AuditEntryResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Audit() => ToActionResult(await reporting.GetAuditLogAsync());

    [HttpGet("dashboard/summary")]
    [ProducesResponseType<DashboardSummaryResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> DashboardSummary() => ToActionResult(await reporting.GetDashboardSummaryAsync());
}
