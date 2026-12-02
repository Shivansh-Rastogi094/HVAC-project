using HvacConnect.Api.Models;
using HvacConnect.Api.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace HvacConnect.Api.Filters;

/// <summary>
/// Binds the caller's identity to the authenticated JWT subject.
/// Requests still carry actor ids (actingUserId, CoordinatorId, AuthorUserId, ...); this filter makes those values
/// trustworthy: any actor id that differs from the token's user is rejected with 403, and missing
/// ActingUserId/AuthorUserId/CoordinatorId/UploadedByUserId values are filled in from the token.
/// Registered globally; anonymous endpoints (login, signup, refresh, logout, health) are skipped.
/// </summary>
public sealed class ActorBindingFilter : IAsyncActionFilter
{
    // Properties on request models that name the user performing the action.
    private static readonly string[] ActorProperties =
        ["ActingUserId", "AuthorUserId", "CoordinatorId", "UserId", "CompletedByUserId", "RaisedByUserId", "UploadedByUserId"];
    // Of those, the ones that may be filled in from the token when the client omits them.
    private static readonly HashSet<string> FillableProperties = ["ActingUserId", "AuthorUserId", "CoordinatorId", "UploadedByUserId"];

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<IAllowAnonymous>().Any())
        {
            await next();
            return;
        }
        if (HvacClaims.UserId(context.HttpContext.User) is not int userId)
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        foreach (var (name, argument) in context.ActionArguments)
        {
            if (string.Equals(name, "actingUserId", StringComparison.OrdinalIgnoreCase) && argument is int queryActor)
            {
                // 0 means the value was absent; model validation has already rejected the request in that case.
                if (queryActor != 0 && queryActor != userId) { context.Result = Mismatch(); return; }
            }
            else if (argument is IActorRequest && !BindRecord(argument, userId))
            {
                context.Result = Mismatch();
                return;
            }
        }
        await next();
    }

    private static bool BindRecord(object record, int userId)
    {
        var type = record.GetType();
        foreach (var propertyName in ActorProperties)
        {
            var property = type.GetProperty(propertyName);
            if (property is null) continue;
            if (property.PropertyType == typeof(string))
            {
                // Multipart form fields arrive as text (e.g. uploadedByUserId on file imports).
                var text = (string?)property.GetValue(record);
                if (string.IsNullOrEmpty(text))
                {
                    if (FillableProperties.Contains(propertyName) && property.CanWrite) property.SetValue(record, userId.ToString());
                }
                else if (text != userId.ToString()) return false;
                continue;
            }
            if (property.PropertyType != typeof(int) && property.PropertyType != typeof(int?)) continue;
            var value = (int?)property.GetValue(record);
            if (value is null or 0)
            {
                // Positional record properties are init-only; reflection can still assign them after binding.
                if (FillableProperties.Contains(propertyName) && property.CanWrite) property.SetValue(record, userId);
            }
            else if (value != userId) return false;
        }
        return true;
    }

    private static ObjectResult Mismatch() =>
        new(new MessageResponse("The acting user in the request does not match the signed-in user."))
            { StatusCode = StatusCodes.Status403Forbidden };
}
