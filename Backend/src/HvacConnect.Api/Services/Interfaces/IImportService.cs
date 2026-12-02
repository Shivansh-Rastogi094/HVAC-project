using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IImportService
{
    Task<ServiceResult<IReadOnlyList<ImportJobListItemResponse>>> ListAsync(ClaimsPrincipal caller);
    Task<ServiceResult<PagedResponse<ImportJobListItemResponse>>> ListPagedAsync(ClaimsPrincipal caller, int page, int pageSize);
    Task<ServiceResult<ImportUploadedResponse>> UploadAsync(ImportUploadRequest request);
    /// <summary>PATCH: validating returns a validation summary, other updates return the job; hence object.</summary>
    Task<ServiceResult<object>> UpdateAsync(int id, ImportUpdateRequest request, ClaimsPrincipal caller);
    Task<ServiceResult<ImportCommittedResponse>> CommitAsync(int id, ClaimsPrincipal caller);
}
