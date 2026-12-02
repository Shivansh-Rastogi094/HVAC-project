using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IVendorService
{
    Task<ServiceResult<IReadOnlyList<VendorListItemResponse>>> ListAsync(ClaimsPrincipal caller);
    Task<ServiceResult<VendorDetailResponse>> GetAsync(int id, ClaimsPrincipal caller);
    Task<ServiceResult<VendorCreatedResponse>> CreateAsync(VendorCreateRequest request);
    Task<ServiceResult<VendorResponse>> UpdateAsync(int id, VendorUpdateRequest request);
    Task<ServiceResult<StaffResponse>> CreateVendorAdminAsync(int vendorId, VendorAdminCreateRequest request);
}
