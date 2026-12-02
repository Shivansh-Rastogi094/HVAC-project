using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Read-only reporting for Super Admins: site audit trail and group dashboard counters.</summary>
public sealed class ReportingService(IUnitOfWork uow) : IReportingService
{
    private const int AuditPageSize = 200;

    public async Task<ServiceResult<IReadOnlyList<AuditEntryResponse>>> GetAuditLogAsync()
    {
        var entries = await uow.SiteLocationHistories.OrderByDescending(x => x.EffectiveDate).Take(AuditPageSize).Select(x => new AuditEntryResponse
        {
            Id = x.Id, SiteLocationId = x.SiteLocationId, ChangeType = x.ChangeType, ReasonNotes = x.ReasonNotes,
            EffectiveDate = x.EffectiveDate, ChangedByUserId = x.ChangedByUserId
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<AuditEntryResponse>>.Ok(entries);
    }

    public async Task<ServiceResult<DashboardSummaryResponse>> GetDashboardSummaryAsync()
    {
        var nowUtc = DateTime.UtcNow;
        var slaBreaches = await uow.ServiceTickets.CountAsync(ticket =>
            ticket.TargetResolutionAt.HasValue &&
            ((ticket.ResolvedAt.HasValue && ticket.ResolvedAt.Value > ticket.TargetResolutionAt.Value) ||
             (!ticket.ResolvedAt.HasValue && ticket.TargetResolutionAt.Value < nowUtc)));

        return ServiceResult<DashboardSummaryResponse>.Ok(new DashboardSummaryResponse(
            Vendors: await uow.Vendors.CountAsync(),
            Customers: await uow.CanonicalCustomers.CountAsync(),
            Locations: await uow.SiteLocations.CountAsync(),
            Assets: await uow.AssetEquipment.CountAsync(),
            OpenTickets: await uow.ServiceTickets.CountAsync(x => x.Status == TicketStatus.Open || x.Status == TicketStatus.Assigned || x.Status == TicketStatus.InProgress),
            SlaBreaches: slaBreaches,
            PendingDuplicates: await uow.DuplicateCandidates.CountAsync(x => x.Decision == DuplicateDecision.PendingReview)));
    }
}
