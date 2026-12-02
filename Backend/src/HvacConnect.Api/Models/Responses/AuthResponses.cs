namespace HvacConnect.Api.Models.Responses;

/// <summary>The signed-in user's profile, as returned by login, refresh, signup and /auth/me.</summary>
public sealed record UserResponse
{
    public int Id { get; init; }
    public string Email { get; init; } = "";
    public string Name { get; init; } = "";
    public string FirstName { get; init; } = "";
    public string LastName { get; init; } = "";
    public string Role { get; init; } = "";
    public int? VendorId { get; init; }
    public string? VendorCode { get; init; }
    public string? VendorName { get; init; }
    public int? CustomerId { get; init; }
    public string? CustomerName { get; init; }
    public string? EmployeeCode { get; init; }
    public string? Specialisation { get; init; }
}

/// <summary>Login/refresh result: the user plus a fresh access/refresh token pair.</summary>
public sealed record SessionResponse
{
    public required UserResponse User { get; init; }
    public required string AccessToken { get; init; }
    public DateTime AccessTokenExpiresAt { get; init; }
    public required string RefreshToken { get; init; }
    public DateTime RefreshTokenExpiresAt { get; init; }
}

public sealed record SignupResponse(UserResponse User);

public sealed record HealthResponse(string Status, string Service);
