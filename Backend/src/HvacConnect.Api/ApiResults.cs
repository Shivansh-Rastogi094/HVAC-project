internal static class ApiResults
{
    // Results.Forbid() needs ASP.NET authentication services, which this API does not register,
    // so it throws and the caller gets a 500. Return a plain 403 with a message instead.
    public static IResult Forbidden(string message = "You do not have permission to perform this action.") =>
        Results.Json(new { message }, statusCode: StatusCodes.Status403Forbidden);
}
