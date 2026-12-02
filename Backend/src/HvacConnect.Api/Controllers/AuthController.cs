using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace HvacConnect.Api.Controllers;

/// <summary>Sign-in, sign-up and session management (JWT access token + rotating refresh token).</summary>
[Route("api/auth")]
public sealed class AuthController(IAuthService auth) : ApiControllerBase
{
    /// <summary>Signs in with email and password. Five failed attempts lock the account for 15 minutes (423).</summary>
    [HttpPost("login"), AllowAnonymous]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Login(LoginRequest request) => ToActionResult(await auth.LoginAsync(request));

    /// <summary>Registers a facility manager (end user) and their company. No session is issued.</summary>
    [HttpPost("signup"), AllowAnonymous]
    [ProducesResponseType<SignupResponse>(StatusCodes.Status201Created)]
    public async Task<IActionResult> Signup(SignupRequest request) => ToActionResult(await auth.SignupAsync(request));

    /// <summary>Exchanges a refresh token for a new access/refresh token pair.</summary>
    [HttpPost("refresh"), AllowAnonymous]
    [ProducesResponseType<SessionResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Refresh(RefreshRequest request) => ToActionResult(await auth.RefreshAsync(request));

    /// <summary>Revokes a refresh token. Anonymous so a client whose access token already expired can still sign out.</summary>
    [HttpPost("logout"), AllowAnonymous]
    public async Task<IActionResult> Logout(RefreshRequest request) => ToActionResult(await auth.LogoutAsync(request));

    /// <summary>The signed-in user's profile.</summary>
    [HttpGet("me")]
    [ProducesResponseType<UserResponse>(StatusCodes.Status200OK)]
    public async Task<IActionResult> Me() => ToActionResult(await auth.GetCurrentUserAsync(CurrentUserId));
}
