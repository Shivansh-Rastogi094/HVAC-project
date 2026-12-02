using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

/// <summary>Ticket comment threads.</summary>
public sealed class CommentService(IUnitOfWork uow) : ICommentService
{
    public async Task<ServiceResult<IReadOnlyList<CommentFeedItemResponse>>> ListAsync(int actingUserId)
    {
        var actor = await uow.Users.GetActiveAsync(actingUserId);
        if (actor is null) return ServiceError.Unauthorized();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        IQueryable<TicketComment> query = uow.TicketComments.Include(c => c.AuthorUser).Include(c => c.Ticket);
        if (actor.Role == UserRole.EndUser) query = query.Where(c => c.Ticket!.CanonicalCustomerId == actor.CustomerId && !c.IsInternalOnly);
        else if (actor.Role == UserRole.Technician) query = query.Where(c => c.Ticket!.AssignedTechnicianId == actor.Id);
        else if (actor.Role == UserRole.VendorAdmin) query = query.Where(c => c.Ticket!.VendorId == actor.VendorId!.Value);
        var comments = await query.OrderBy(x => x.CreatedAt).Select(x => new CommentFeedItemResponse
        {
            Id = x.Id, TicketId = x.Ticket!.TicketNumber, Author = x.AuthorUser!.FirstName + " " + x.AuthorUser.LastName,
            Role = x.AuthorUser.Role.ToString(), CommentType = x.CommentType.ToString(), Time = x.CreatedAt,
            Text = x.CommentText, IsInternal = x.IsInternalOnly
        }).ToListAsync();
        return ServiceResult<IReadOnlyList<CommentFeedItemResponse>>.Ok(comments);
    }

    public async Task<ServiceResult<CommentCreatedResponse>> AddAsync(int ticketId, CommentCreateRequest x)
    {
        var text = x.CommentText?.Trim() ?? "";
        if (text.Length < 2 || text.Length > 2000) return ServiceError.Validation("commentText", "Comment text must be 2–2000 characters.");
        var actor = await uow.Users.GetActiveAsync(x.AuthorUserId);
        if (actor is null) return ServiceError.Unauthorized();
        if (actor.Role == UserRole.VendorAdmin && !actor.VendorId.HasValue) return ServiceError.Forbidden();
        if (actor.Role == UserRole.EndUser && x.IsInternalOnly) return ServiceError.Forbidden();
        var ticket = await uow.ServiceTickets.FirstOrDefaultAsync(t => t.Id == ticketId);
        if (ticket is null) return ServiceError.NotFound();
        if (actor.Role == UserRole.EndUser && ticket.CanonicalCustomerId != actor.CustomerId ||
            actor.Role == UserRole.Technician && ticket.AssignedTechnicianId != actor.Id) return ServiceError.Forbidden();
        if (actor.Role == UserRole.VendorAdmin && ticket.VendorId != actor.VendorId!.Value) return ServiceError.Forbidden();
        var type = x.CommentType ?? CommentType.UserComment;
        if (type is not (CommentType.UserComment or CommentType.WorkNote))
            return ServiceError.Validation("commentType", "Choose a customer comment or a work note. Resolution and status comments are recorded by ticket actions.");
        var comment = new TicketComment { TicketId = ticketId, AuthorUserId = actor.Id, CommentType = type, CommentText = text, IsInternalOnly = x.IsInternalOnly };
        uow.TicketComments.Add(comment);
        await uow.SaveChangesAsync();
        return ServiceResult<CommentCreatedResponse>.Created($"/api/tickets/{ticketId}/comments/{comment.Id}", new CommentCreatedResponse
        {
            Id = comment.Id, TicketId = comment.TicketId, AuthorUserId = comment.AuthorUserId, CommentType = comment.CommentType.ToString(),
            CommentText = comment.CommentText, IsInternalOnly = comment.IsInternalOnly, CreatedAt = comment.CreatedAt
        });
    }
}
