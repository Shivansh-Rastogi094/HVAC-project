using System.Reflection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.Primitives;

/// <summary>
/// Binds the caller's identity to the authenticated JWT subject.
/// Handlers still read actor ids from the request (actingUserId, CoordinatorId, AuthorUserId, ...); this filter makes
/// those values trustworthy: any actor id that differs from the token's user is rejected with 403, and missing
/// ActingUserId/AuthorUserId/CoordinatorId values are filled in from the token.
/// </summary>
internal sealed class ActorBindingFilter : IEndpointFilter
{
    // Properties on request records that name the user performing the action.
    private static readonly string[] ActorProperties =
        ["ActingUserId", "AuthorUserId", "CoordinatorId", "UserId", "CompletedByUserId", "RaisedByUserId"];
    // Of those, the ones that may be filled in from the token when the client omits them.
    private static readonly HashSet<string> FillableProperties = ["ActingUserId", "AuthorUserId", "CoordinatorId"];
    private const string FormActorField = "uploadedByUserId";

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (HvacClaims.UserId(http.User) is not int userId) return Results.Unauthorized();
        var parameters = http.GetEndpoint()?.Metadata.GetMetadata<MethodInfo>()?.GetParameters();

        for (var i = 0; i < context.Arguments.Count; i++)
        {
            var argument = context.Arguments[i];
            var name = parameters is not null && i < parameters.Length ? parameters[i].Name : null;

            if (string.Equals(name, "actingUserId", StringComparison.OrdinalIgnoreCase) && argument is int queryActor)
            {
                // 0 means the value was absent; parameter binding has already failed and will answer 400.
                if (queryActor != 0 && queryActor != userId) return Mismatch();
            }
            else if (argument is HttpRequest { HasFormContentType: true } request)
            {
                var form = await request.ReadFormAsync();
                var supplied = form[FormActorField];
                if (StringValues.IsNullOrEmpty(supplied))
                {
                    var fields = form.ToDictionary(x => x.Key, x => x.Value);
                    fields[FormActorField] = userId.ToString();
                    http.Features.Set<IFormFeature>(new FormFeature(new FormCollection(fields, form.Files)));
                }
                else if (supplied.ToString() != userId.ToString()) return Mismatch();
            }
            else if (argument is not null && argument.GetType().Assembly == typeof(ActorBindingFilter).Assembly)
            {
                if (!BindRecord(argument, userId)) return Mismatch();
            }
        }
        return await next(context);
    }

    private static bool BindRecord(object record, int userId)
    {
        var type = record.GetType();
        foreach (var propertyName in ActorProperties)
        {
            var property = type.GetProperty(propertyName);
            if (property is null || (property.PropertyType != typeof(int) && property.PropertyType != typeof(int?))) continue;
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

    private static IResult Mismatch() =>
        ApiResults.Forbidden("The acting user in the request does not match the signed-in user.");
}
