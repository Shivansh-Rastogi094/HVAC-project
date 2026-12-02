using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IAssetService
{
    Task<ServiceResult<IReadOnlyList<AssetListItemResponse>>> ListAsync(int actingUserId);
    Task<ServiceResult<AssetCreatedResponse>> CreateAsync(AssetCreateRequest request);
}
