namespace HvacConnect.Api.Common;

/// <summary>How a service call turned out; controllers translate this into an HTTP response.</summary>
public enum ResultKind
{
    Ok,
    Created,
    NoContent,
    BadRequest,
    Unauthorized,
    Forbidden,
    NotFound,
    Conflict,
    ValidationFailed,
    Locked
}

/// <summary>A failed outcome. Converts implicitly to any <see cref="ServiceResult{T}"/>.</summary>
public sealed record ServiceError(ResultKind Kind, string? Message = null, IDictionary<string, string[]>? ValidationErrors = null)
{
    public static ServiceError BadRequest(string message) => new(ResultKind.BadRequest, message);
    public static ServiceError Unauthorized() => new(ResultKind.Unauthorized);
    public static ServiceError Forbidden(string message = "You do not have permission to perform this action.") => new(ResultKind.Forbidden, message);
    public static ServiceError NotFound() => new(ResultKind.NotFound);
    public static ServiceError Conflict(string message) => new(ResultKind.Conflict, message);
    public static ServiceError Locked(string message) => new(ResultKind.Locked, message);
    public static ServiceError Validation(IDictionary<string, string[]> errors) => new(ResultKind.ValidationFailed, ValidationErrors: errors);
    public static ServiceError Validation(string field, string message) => Validation(new Dictionary<string, string[]> { [field] = [message] });
}

/// <summary>Marker payload for results that carry no body (204 No Content).</summary>
public readonly record struct NoBody;

/// <summary>Outcome of a service operation: either a value (with 200/201/204 semantics) or a <see cref="ServiceError"/>.</summary>
public sealed class ServiceResult<T>
{
    private ServiceResult(ResultKind kind, T? value, string? location, ServiceError? error)
    {
        Kind = kind;
        Value = value;
        Location = location;
        Error = error;
    }

    public ResultKind Kind { get; }
    public T? Value { get; }
    /// <summary>Resource URI for 201 Created responses.</summary>
    public string? Location { get; }
    public ServiceError? Error { get; }
    public bool Succeeded => Error is null;

    public static ServiceResult<T> Ok(T value) => new(ResultKind.Ok, value, null, null);
    public static ServiceResult<T> Created(string location, T value) => new(ResultKind.Created, value, location, null);
    public static ServiceResult<T> NoContent() => new(ResultKind.NoContent, default, null, null);

    public static implicit operator ServiceResult<T>(ServiceError error) => new(error.Kind, default, null, error);
}
