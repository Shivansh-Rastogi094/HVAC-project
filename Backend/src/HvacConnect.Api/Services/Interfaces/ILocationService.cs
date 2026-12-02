using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface ILocationService
{
    Task<ServiceResult<IReadOnlyList<LocationListItemResponse>>> ListAsync(int actingUserId);
    Task<ServiceResult<LocationResponse>> CreateAsync(LocationCreateRequest request);
}
