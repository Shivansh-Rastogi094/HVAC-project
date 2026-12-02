using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IReportingService
{
    Task<ServiceResult<IReadOnlyList<AuditEntryResponse>>> GetAuditLogAsync();
    Task<ServiceResult<DashboardSummaryResponse>> GetDashboardSummaryAsync();
}
