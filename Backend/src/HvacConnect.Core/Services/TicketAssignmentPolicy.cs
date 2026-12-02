using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;

namespace HvacConnect.Core.Services;

public enum TicketAssignmentFailure
{
    None,
    Forbidden,
    Conflict,
    BadRequest
}

public readonly record struct TicketAssignmentAuthorization(
    bool IsAllowed,
    string ErrorMessage,
    TicketAssignmentFailure Failure);

public static class TicketAssignmentPolicy
{
    public static TicketAssignmentAuthorization AuthorizeTicket(User actor, ServiceTicket ticket)
    {
        if (actor.Role is not (UserRole.SuperAdmin or UserRole.VendorAdmin or UserRole.ServiceCoordinator))
        {
            return Deny(TicketAssignmentFailure.Forbidden, "Your role is not permitted to assign technicians.");
        }

        if (ticket.Status is not (TicketStatus.Open or TicketStatus.Assigned))
        {
            return Deny(TicketAssignmentFailure.Conflict, "Technicians can only be assigned to Open or Assigned tickets.");
        }

        if (actor.Role == UserRole.VendorAdmin &&
            (actor.VendorId == null || ticket.VendorId != actor.VendorId))
        {
            return Deny(TicketAssignmentFailure.Forbidden, "This ticket is outside your vendor scope.");
        }

        if (actor.Role == UserRole.ServiceCoordinator && ticket.OwnerCoordinatorId != actor.Id)
        {
            if (ticket.OwnerCoordinatorId.HasValue)
            {
                return Deny(TicketAssignmentFailure.Forbidden, "Only the ticket's owning coordinator may assign a technician.");
            }
        }

        return Allow();
    }

    public static TicketAssignmentAuthorization AuthorizeTechnician(
        User actor,
        ServiceTicket ticket,
        User technician)
    {
        var ticketAuthorization = AuthorizeTicket(actor, ticket);
        if (!ticketAuthorization.IsAllowed)
        {
            return ticketAuthorization;
        }

        if (technician.Role != UserRole.Technician || !technician.IsActive)
        {
            return Deny(TicketAssignmentFailure.BadRequest, "Select an active technician.");
        }

        if (technician.AvailabilityStatus == TechnicianAvailability.OffDuty)
        {
            return Deny(TicketAssignmentFailure.BadRequest, "An OffDuty technician cannot be assigned.");
        }

        if (technician.VendorId == null ||
            technician.Vendor == null ||
            !technician.Vendor.IsActive ||
            technician.Vendor.Status != VendorStatus.Active)
        {
            return Deny(TicketAssignmentFailure.BadRequest, "The technician must belong to an active vendor.");
        }

        if (actor.Role == UserRole.VendorAdmin && technician.VendorId != actor.VendorId)
        {
            return Deny(TicketAssignmentFailure.Forbidden, "You can only assign technicians from your vendor.");
        }

        return Allow();
    }

    private static TicketAssignmentAuthorization Allow() =>
        new(true, string.Empty, TicketAssignmentFailure.None);

    private static TicketAssignmentAuthorization Deny(TicketAssignmentFailure failure, string message) =>
        new(false, message, failure);
}
