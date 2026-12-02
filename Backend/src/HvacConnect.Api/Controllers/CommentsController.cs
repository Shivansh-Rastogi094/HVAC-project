using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace HvacConnect.Api.Controllers;

/// <summary>Comment feed across all tickets visible to the acting user.</summary>
[Route("api/comments")]
public sealed class CommentsController(ICommentService comments) : ApiControllerBase
{
    [HttpGet]
    [ProducesResponseType<IReadOnlyList<CommentFeedItemResponse>>(StatusCodes.Status200OK)]
    public async Task<IActionResult> List([FromQuery, BindRequired] int actingUserId) => ToActionResult(await comments.ListAsync(actingUserId));
}
