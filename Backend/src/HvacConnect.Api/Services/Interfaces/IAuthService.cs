using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IAuthService
{
    Task<ServiceResult<SessionResponse>> LoginAsync(LoginRequest request);
    Task<ServiceResult<SignupResponse>> SignupAsync(SignupRequest request);
    Task<ServiceResult<SessionResponse>> RefreshAsync(RefreshRequest request);
    Task<ServiceResult<NoBody>> LogoutAsync(RefreshRequest request);
    Task<ServiceResult<UserResponse>> GetCurrentUserAsync(int? userId);
}
