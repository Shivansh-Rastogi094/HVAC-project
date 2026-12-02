using HvacConnect.Api.Common;
using HvacConnect.Api.Mapping;
using HvacConnect.Api.Models.Requests;
using HvacConnect.Api.Models.Responses;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Core.Domain.Entities;
using HvacConnect.Core.Domain.Enums;
using HvacConnect.Core.Services;
using HvacConnect.Core.Validation;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Services;

public sealed class AuthService(IUnitOfWork uow, IJwtTokenService jwt, IRefreshTokenService refreshTokens) : IAuthService
{
    private const int MaxFailedLogins = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    public async Task<ServiceResult<SessionResponse>> LoginAsync(LoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrEmpty(request.Password)) return ServiceError.Unauthorized();
        var email = request.Email.Trim().ToLowerInvariant();
        var user = await uow.Users.GetByEmailWithOrganisationAsync(email);
        if (user is null || !user.IsActive) return ServiceError.Unauthorized();
        var now = DateTime.UtcNow;
        if (user.LockoutEndAt > now) return ServiceError.Locked("Account temporarily locked after failed login attempts.");
        if (!PasswordService.VerifyPassword(request.Password, user.PasswordHash))
        {
            user.FailedLoginCount++;
            if (user.FailedLoginCount >= MaxFailedLogins) { user.LockoutEndAt = now.Add(LockoutDuration); user.FailedLoginCount = 0; }
            await uow.SaveChangesAsync();
            return ServiceError.Unauthorized();
        }
        user.FailedLoginCount = 0; user.LockoutEndAt = null; user.LastLoginAt = now;
        var refresh = refreshTokens.Issue(user.Id);
        await uow.SaveChangesAsync();
        return ServiceResult<SessionResponse>.Ok(user.ToSessionResponse(jwt.CreateAccessToken(user), refresh));
    }

    /// <summary>Signup only creates the account; no session is issued, so the user must sign in afterwards.</summary>
    public async Task<ServiceResult<SignupResponse>> SignupAsync(SignupRequest request)
    {
        var email = request.Email?.Trim().ToLowerInvariant() ?? "";
        var names = request.Name?.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        var firstName = request.FirstName?.Trim() ?? names.ElementAtOrDefault(0) ?? "";
        var lastName = request.LastName?.Trim() ?? names.ElementAtOrDefault(1) ?? "";
        var company = request.CompanyName?.Trim() ?? "";
        var address = request.BillingAddress?.Trim() ?? "";

        var problems = new Dictionary<string, string[]>();
        var firstCheck = InputValidator.ValidatePersonName(firstName, "First name");
        var lastCheck = InputValidator.ValidatePersonName(lastName, "Last name");
        var passwordCheck = InputValidator.ValidatePassword(request.Password);
        if (!firstCheck.isValid) problems["firstName"] = [firstCheck.errorMessage];
        if (!lastCheck.isValid) problems["lastName"] = [lastCheck.errorMessage];
        if (!InputValidator.ValidateEmail(email).isValid) problems["email"] = ["Enter a valid email address."];
        if (!passwordCheck.isValid) problems["password"] = [passwordCheck.errorMessage];
        if (!InputValidator.ValidateOrganizationName(company, "Company name", 2, 200).isValid) problems["companyName"] = ["Company name must be 2–200 characters and contain a letter."];
        if (!InputValidator.ValidateRequiredText(address, "Billing address", 5, 255).isValid) problems["billingAddress"] = ["Billing address must be 5–255 characters."];
        if (problems.Count > 0) return ServiceError.Validation(problems);
        if (await uow.Users.EmailExistsAsync(email)) return ServiceError.Conflict("An account with this email already exists.");

        string customerCode;
        do { customerCode = $"CUST-{Random.Shared.Next(10000, 100000)}"; }
        while (await uow.CanonicalCustomers.AnyAsync(c => c.CanonicalCode == customerCode));

        await using var transaction = await uow.BeginTransactionAsync();
        var customer = new CanonicalCustomer
        {
            CanonicalCode = customerCode, CustomerName = company, NormalizedName = DuplicateMatchingEngine.NormalizeCustomerName(company),
            PrimaryContactName = $"{firstName} {lastName}", PrimaryContactEmail = email, BillingAddress = address,
            CustomerType = CustomerType.Commercial, IsSelfRegistered = true, Status = CustomerStatus.Active
        };
        uow.CanonicalCustomers.Add(customer);
        await uow.SaveChangesAsync();
        var user = new User
        {
            FirstName = firstName, LastName = lastName, Email = email, PasswordHash = PasswordService.HashPassword(request.Password!),
            Role = UserRole.EndUser, IsActive = true, CustomerId = customer.Id
        };
        uow.Users.Add(user);
        await uow.SaveChangesAsync();
        await transaction.CommitAsync();
        user.Customer = customer;
        return ServiceResult<SignupResponse>.Created("/api/auth/me", new SignupResponse(user.ToUserResponse()));
    }

    public async Task<ServiceResult<SessionResponse>> RefreshAsync(RefreshRequest request)
    {
        var rotated = await refreshTokens.RotateAsync(request.RefreshToken);
        if (rotated is not { } session) return ServiceError.Unauthorized();
        return ServiceResult<SessionResponse>.Ok(session.User.ToSessionResponse(jwt.CreateAccessToken(session.User), session.Refresh));
    }

    public async Task<ServiceResult<NoBody>> LogoutAsync(RefreshRequest request)
    {
        await refreshTokens.RevokeAsync(request.RefreshToken);
        return ServiceResult<NoBody>.NoContent();
    }

    public async Task<ServiceResult<UserResponse>> GetCurrentUserAsync(int? userId)
    {
        var user = await uow.Users.GetActiveWithOrganisationAsync(userId);
        return user is null ? ServiceError.Unauthorized() : ServiceResult<UserResponse>.Ok(user.ToUserResponse());
    }
}
