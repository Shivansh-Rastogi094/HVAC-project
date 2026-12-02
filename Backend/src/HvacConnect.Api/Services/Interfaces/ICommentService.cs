using System.Security.Claims;
using HvacConnect.Api.Common;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;

namespace HvacConnect.Api.Services.Interfaces;

public interface ICommentService
{
    Task<ServiceResult<IReadOnlyList<CommentFeedItemResponse>>> ListAsync(int actingUserId);
    Task<ServiceResult<CommentCreatedResponse>> AddAsync(int ticketId, CommentCreateRequest request);
}
