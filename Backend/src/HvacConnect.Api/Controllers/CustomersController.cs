using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Canonical customer registry and vendor brand accounts. Lists are scoped to what the acting user may see.</summary>
[Route("api")]
public sealed class CustomersController(ICustomerService customers) : ApiControllerBase
{
    [HttpGet("customers")]
    [ProducesResponseType<IReadOnlyList<CustomerListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId) => ToActionResult(await customers.ListAsync(actingUserId));

    [HttpPost("customers"), Authorize(Policy = RolePolicies.SuperAdmin)]
    [ProducesResponseType<CustomerResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(CustomerCreateRequest request) => ToActionResult(await customers.CreateAsync(request));

    [HttpGet("brand-accounts")]
    [ProducesResponseType<IReadOnlyList<BrandAccountResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> ListBrandAccounts([FromQuery, BindRequired] int actingUserId) => ToActionResult(await customers.ListBrandAccountsAsync(actingUserId));
}
