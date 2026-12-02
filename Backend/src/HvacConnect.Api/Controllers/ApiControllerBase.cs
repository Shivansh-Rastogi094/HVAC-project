using HvacConnect.Api.Common;
using HvacConnect.Api.Models;
using HvacConnect.Api.Security;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>
/// Base for all API controllers. Controllers stay thin: bind the request, call one service method,
/// and translate its <see cref="ServiceResult{T}"/> into an HTTP response here.
/// </summary>
[ApiController]
[Produces("application/json")]
public abstract class ApiControllerBase : ControllerBase
{
    /// <summary>RFC 9110 "400 Bad Request" reference, included in every validation problem response.</summary>
    private const string ValidationProblemType = "https://tools.ietf.org/html/rfc9110#section-15.5.1";

    /// <summary>The signed-in user's id from the access token.</summary>
    protected int? CurrentUserId => HvacClaims.UserId(User);

    protected IActionResult ToActionResult<T>(ServiceResult<T> result)
    {
        if (result.Error is { } error) return ToErrorResult(error);
        return result.Kind switch
        {
            ResultKind.Created => Created(result.Location, result.Value),
            ResultKind.NoContent => NoContent(),
            _ => Ok(result.Value)
        };
    }

    private IActionResult ToErrorResult(ServiceError error) => error.Kind switch
    {
        ResultKind.BadRequest => BadRequest(new MessageResponse(error.Message!)),
        ResultKind.Unauthorized => Unauthorized(),
        ResultKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new MessageResponse(error.Message!)),
        ResultKind.NotFound => NotFound(),
        ResultKind.Conflict => Conflict(new MessageResponse(error.Message!)),
        ResultKind.Locked => StatusCode(StatusCodes.Status423Locked, new MessageResponse(error.Message!)),
        ResultKind.ValidationFailed => ValidationProblem(new ValidationProblemDetails(error.ValidationErrors!) { Type = ValidationProblemType }),
        _ => StatusCode(StatusCodes.Status500InternalServerError)
    };
}
