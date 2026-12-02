using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IDuplicateService
{
    Task<ServiceResult<IReadOnlyList<DuplicateCandidateResponse>>> ListPendingAsync(ClaimsPrincipal caller);
    Task<ServiceResult<DuplicateDecisionResponse>> DecideAsync(int id, DuplicateDecisionRequest request);
}
