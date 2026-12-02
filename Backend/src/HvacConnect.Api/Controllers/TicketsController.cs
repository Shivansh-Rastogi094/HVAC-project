using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Service tickets: register, detail, dispatch (claim / take over / assign), lifecycle and comments.</summary>
[Route("api/tickets")]
public sealed class TicketsController(ITicketService tickets, ICommentService comments) : ApiControllerBase
{
    /// <summary>Tickets visible to the acting user, newest first.</summary>
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<TicketListItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId, [FromQuery] TicketQuery query) =>
        ToActionResult(await tickets.ListAsync(actingUserId, query));

    [HttpGet("{id:int}")]
    [ProducesResponseType<TicketDetailResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Get(int id, [FromQuery, BindRequired] int actingUserId) => ToActionResult(await tickets.GetAsync(id, actingUserId));

    [HttpPost]
    [ProducesResponseType<TicketCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Create(TicketCreateRequest request) => ToActionResult(await tickets.CreateAsync(request));

    /// <summary>Changes priority, or status (same rules as POST {id}/status). Technician assignment uses POST {id}/assign.</summary>
    [HttpPatch("{id:int}")]
    public async Task<IActionResult> Update(int id, TicketUpdateRequest request) => ToActionResult(await tickets.UpdateAsync(id, request));

    /// <summary>Takes ownership of an unclaimed ticket (Service Coordinator / Super Admin).</summary>
    [HttpPost("{id:int}/claim")]
    [ProducesResponseType<TicketClaimResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Claim(int id, TicketClaimRequest request) => ToActionResult(await tickets.ClaimAsync(id, request));

    /// <summary>Takes ownership from another coordinator; a reason is required.</summary>
    [HttpPost("{id:int}/takeover")]
    [ProducesResponseType<TicketClaimResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Takeover(int id, TicketTakeoverRequest request) => ToActionResult(await tickets.TakeoverAsync(id, request));

    /// <summary>Assigns a technician. Coordinators must have claimed the ticket; the current technician cannot be re-assigned.</summary>
    [HttpPost("{id:int}/assign")]
    [ProducesResponseType<TicketAssignmentResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Assign(int id, TicketAssignRequest request) => ToActionResult(await tickets.AssignAsync(id, request));

    /// <summary>Moves the ticket one step forward in its lifecycle (Resolved requires resolution notes).</summary>
    [HttpPost("{id:int}/status")]
    [ProducesResponseType<TicketStatusResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> UpdateStatus(int id, TicketStatusRequest request) => ToActionResult(await tickets.UpdateStatusAsync(id, request));

    /// <summary>Reopens a closed ticket (the customer's end user only).</summary>
    [HttpPost("{id:int}/reopen")]
    [ProducesResponseType<TicketReopenResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Reopen(int id, ActingUserRequest request) => ToActionResult(await tickets.ReopenAsync(id, request));

    /// <summary>Technicians ranked for this ticket by specialisation match, then workload.</summary>
    [HttpGet("{id:int}/technician-suggestions")]
    [ProducesResponseType<IReadOnlyList<TechnicianSuggestionResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> TechnicianSuggestions(int id, [FromQuery, BindRequired] int actingUserId) =>
        ToActionResult(await tickets.SuggestTechniciansAsync(id, actingUserId));

    [HttpPost("{id:int}/comments")]
    [ProducesResponseType<CommentCreatedResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> AddComment(int id, CommentCreateRequest request) => ToActionResult(await comments.AddAsync(id, request));
}
