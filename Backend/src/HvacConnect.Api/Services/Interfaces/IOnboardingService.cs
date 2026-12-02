using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IOnboardingService
{
    Task<ServiceResult<IReadOnlyList<OnboardingListItemResponse>>> ListAsync(ClaimsPrincipal caller);
    Task<ServiceResult<OnboardingItemResponse>> AddItemAsync(int vendorId, ChecklistCreateRequest request);
    Task<ServiceResult<OnboardingItemResponse>> UpdateItemAsync(int id, OnboardingUpdateRequest request);
    Task<ServiceResult<NoBody>> DeleteItemAsync(int id, int actingUserId);
    Task<ServiceResult<Phase1ApprovalResponse>> ApprovePhase1Async(int vendorId, ActingUserRequest request);
    Task<ServiceResult<VendorResponse>> CompleteAsync(int vendorId, ActingUserRequest request);
}
