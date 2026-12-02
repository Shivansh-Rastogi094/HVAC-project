using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Liveness probe.</summary>
[Route("api/health")]
public sealed class HealthController : ApiControllerBase
{
    [HttpGet, AllowAnonymous]
    [ProducesResponseType<HealthResponse>(StatusCodes.Status200OK)]
    public IActionResult Get() => Ok(new HealthResponse("ok", "HvacConnect.Api"));
}
