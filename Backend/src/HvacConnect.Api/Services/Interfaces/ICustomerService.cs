using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface ICustomerService
{
    Task<ServiceResult<IReadOnlyList<CustomerListItemResponse>>> ListAsync(int actingUserId);
    Task<ServiceResult<IReadOnlyList<BrandAccountResponse>>> ListBrandAccountsAsync(int actingUserId);
    Task<ServiceResult<CustomerResponse>> CreateAsync(CustomerCreateRequest request);
}
