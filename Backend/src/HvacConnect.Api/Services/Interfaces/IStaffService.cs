using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface IStaffService
{
    Task<ServiceResult<IReadOnlyList<TechnicianListItemResponse>>> ListTechniciansAsync(int actingUserId, int? vendorId);
    Task<ServiceResult<StaffResponse>> CreateTechnicianAsync(TechnicianCreateRequest request);
    Task<ServiceResult<TechnicianAvailabilityResponse>> UpdateAvailabilityAsync(int technicianId, TechnicianAvailabilityRequest request);
    Task<ServiceResult<TechnicianScheduleResponse>> GetScheduleAsync(int technicianId, int actingUserId);
    Task<ServiceResult<IReadOnlyList<CoordinatorListItemResponse>>> ListCoordinatorsAsync(int actingUserId, int? vendorId);
    Task<ServiceResult<StaffResponse>> CreateCoordinatorAsync(CoordinatorCreateRequest request);
}
