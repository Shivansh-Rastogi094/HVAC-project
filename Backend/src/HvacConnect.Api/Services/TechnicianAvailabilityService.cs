using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

public sealed class TechnicianAvailabilityService(IUnitOfWork uow) : ITechnicianAvailabilityService
{
    /// <summary>OnJob while the technician has an Assigned/In Progress ticket; back to Available once they have none.</summary>
    public async Task RefreshAsync(int technicianId)
    {
        var tech = await uow.Users.FirstOrDefaultAsync(u => u.Id == technicianId && u.Role == UserRole.Technician);
        if (tech is null) return;
        var onJob = await uow.ServiceTickets.AnyAsync(t => t.AssignedTechnicianId == technicianId &&
            (t.Status == TicketStatus.Assigned || t.Status == TicketStatus.InProgress));
        if (onJob) tech.AvailabilityStatus = TechnicianAvailability.OnJob;
        else if (tech.AvailabilityStatus == TechnicianAvailability.OnJob) tech.AvailabilityStatus = TechnicianAvailability.Available;
        await uow.SaveChangesAsync();
    }
}
