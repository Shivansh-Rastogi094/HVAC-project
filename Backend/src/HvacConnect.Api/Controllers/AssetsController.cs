using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>HVAC / refrigeration equipment registry.</summary>
[Route("api/assets")]
public sealed class AssetsController(IAssetService assets) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<AssetListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId) => ToActionResult(await assets.ListAsync(actingUserId));

    [HttpPost]
    [ProducesResponseType<AssetCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(AssetCreateRequest request) => ToActionResult(await assets.CreateAsync(request));
}
