using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface ITicketService
{
    Task<ServiceResult<IReadOnlyList<TicketListItemResponse>>> ListAsync(int actingUserId, TicketQuery query);
    Task<ServiceResult<TicketDetailResponse>> GetAsync(int id, int actingUserId);
    Task<ServiceResult<TicketCreatedResponse>> CreateAsync(TicketCreateRequest request);
    /// <summary>PATCH: a status change is delegated to <see cref="UpdateStatusAsync"/>, so the result is either DTO.</summary>
    Task<ServiceResult<object>> UpdateAsync(int id, TicketUpdateRequest request);
    Task<ServiceResult<TicketClaimResponse>> ClaimAsync(int id, TicketClaimRequest request);
    Task<ServiceResult<TicketClaimResponse>> TakeoverAsync(int id, TicketTakeoverRequest request);
    Task<ServiceResult<TicketAssignmentResponse>> AssignAsync(int id, TicketAssignRequest request);
    Task<ServiceResult<TicketStatusResponse>> UpdateStatusAsync(int id, TicketStatusRequest request);
    Task<ServiceResult<TicketReopenResponse>> ReopenAsync(int id, ActingUserRequest request);
    Task<ServiceResult<IReadOnlyList<TechnicianSuggestionResponse>>> SuggestTechniciansAsync(int id, int actingUserId);
}
