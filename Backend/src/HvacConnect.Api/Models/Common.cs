namespace HvacConnect.Api.Models;

/// <summary>
/// Marks a request body whose actor fields (ActingUserId, AuthorUserId, CoordinatorId, ...) are checked against,
/// and filled from, the signed-in user by <see cref="Filters.ActorBindingFilter"/>.
/// </summary>
public interface IActorRequest;

/// <summary>Error/info body used for 400/403/409/423 responses: <c>{ "message": "..." }</c>.</summary>
public sealed record MessageResponse(string Message);

/// <summary>A server-paginated slice of a list, with enough metadata to render page controls.</summary>
public sealed record PagedResponse<T>
{
    public IReadOnlyList<T> Items { get; init; } = [];
    public int Page { get; init; }
    public int PageSize { get; init; }
    public int TotalItems { get; init; }
    public int TotalPages { get; init; }
}
