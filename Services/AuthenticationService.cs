using System.Security.Cryptography;
using System.Security.Claims;
using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Services;

public interface IAuthService
{
    Task<AuthResult> RegisterAsync(RegistrationViewModel model);
    /// <summary>Checks the password for a login page that accepts only <paramref name="role"/> (Admin or Client).</summary>
    Task<AuthResult> SignInAsync(string email, string password, string role);
    ClaimsPrincipal CreatePrincipal(User user, int? clientId);
    /// <summary>Changes the signed-in user's password; the current one must be right.</summary>
    Task<ServiceResult> ChangePasswordAsync(int userId, string currentPassword, string newPassword);
    /// <summary>
    /// Operations resets a client's forgotten password (the simulator sends no email). Returns a one-time temporary
    /// password to read out to the client, and logs the reset on the client's activity. Only client logins can be reset.
    /// </summary>
    Task<(ServiceResult Result, string? TemporaryPassword)> ResetClientPasswordAsync(int clientId, int adminUserId);
}

public record AuthResult(bool Succeeded, string? Error = null, User? User = null, int? ClientId = null);

public static class AppClaims
{
    public const string ClientId = "aiw:client_id";
}

public static class ClaimsPrincipalExtensions
{
    /// <summary>The signed-in client's id, from their cookie. Never read a client id from the URL for a client.</summary>
    public static int? GetClientId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(AppClaims.ClientId), out var id) ? id : null;

    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("The current user has no user id claim.");
}

/// <summary>Registration and password checks. The cookie itself is issued by AccountController.</summary>
public sealed class AuthenticationService(IUserRepository users, IClientRepository clients, IAdminRepository admin, IPasswordHasher<User> hasher, TimeProvider clock) : IAuthService
{
    public const int MaxFailedAttempts = 5;
    public static readonly TimeSpan LockoutPeriod = TimeSpan.FromMinutes(15);

    // One message for an unknown email, a wrong password and the wrong login page, so the form can't be used to find
    // out which emails exist or which belong to admins.
    private const string InvalidCredentials = "Email or password is incorrect.";

    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<User>().HashPassword(new User(), Guid.NewGuid().ToString()));

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<AuthResult> RegisterAsync(RegistrationViewModel model)
    {
        var email = model.Email.Trim().ToLowerInvariant();
        if (await users.GetByEmailAsync(email) is not null)
            return new AuthResult(false, "An account with this email already exists. Sign in instead.");
        try
        {
            var hash = hasher.HashPassword(new User { Email = email }, model.Password);
            var (userId, clientId) = await users.RegisterClientAsync(new NewClientRegistration(model.FullName.Trim(), email, model.Mobile.Trim(), hash, Now));
            return new AuthResult(true, User: await users.GetByIdAsync(userId), ClientId: clientId);
        }
        catch (DuplicateValueException ex)
        {
            return new AuthResult(false, ex.Message);
        }
    }

    public async Task<AuthResult> SignInAsync(string email, string password, string role)
    {
        var user = await users.GetByEmailAsync(email);
        if (user is null)
        {
            // Hash anyway, so an unknown email takes as long as a wrong password.
            hasher.VerifyHashedPassword(new User(), DummyHash.Value, password);
            return new AuthResult(false, InvalidCredentials);
        }
        if (user.LockoutEndsAt is { } until && until > Now)
            return new AuthResult(false, $"Too many wrong passwords. Try again after {until.Add(IndiaTime.Offset):HH:mm} (India time).");

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed)
        {
            var locking = user.FailedLoginCount + 1 >= MaxFailedAttempts;
            await users.RecordFailedLoginAsync(user.UserId, locking ? Now.Add(LockoutPeriod) : null);
            return new AuthResult(false, locking ? $"Too many wrong passwords. The account is locked for {LockoutPeriod.TotalMinutes:0} minutes." : InvalidCredentials);
        }
        // The right password on the wrong login page: same message, and it doesn't count as a failure.
        if (user.RoleName != role) return new AuthResult(false, InvalidCredentials);
        if (!user.IsActive) return new AuthResult(false, "This account is disabled. Contact support.");

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            await users.UpdatePasswordHashAsync(user.UserId, hasher.HashPassword(user, password));
        await users.RecordSuccessfulLoginAsync(user.UserId, Now);

        var clientId = user.RoleName == Roles.Client ? await clients.GetClientIdForUserAsync(user.UserId) : null;
        return new AuthResult(true, User: user, ClientId: clientId);
    }

    public async Task<ServiceResult> ChangePasswordAsync(int userId, string currentPassword, string newPassword)
    {
        var user = await users.GetByIdAsync(userId);
        if (user is null) return ServiceResult.Fail("Your account could not be found. Sign in again.");
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, currentPassword) == PasswordVerificationResult.Failed)
            return ServiceResult.Fail("Your current password is incorrect.");
        if (currentPassword == newPassword) return ServiceResult.Fail("Choose a new password that is different from the current one.");
        await users.UpdatePasswordHashAsync(userId, hasher.HashPassword(user, newPassword));
        return ServiceResult.Ok;
    }

    public async Task<(ServiceResult Result, string? TemporaryPassword)> ResetClientPasswordAsync(int clientId, int adminUserId)
    {
        var profile = await clients.GetProfileAsync(clientId);
        var user = profile is null ? null : await users.GetByIdAsync(profile.Client.UserId);
        if (user is null || user.RoleName != Roles.Client) return (ServiceResult.Fail("Client not found."), null);

        // Easy to read out over the phone: a word, four digits and a symbol (it meets the password rules).
        string[] words = ["Lotus", "Banyan", "Monsoon", "Saffron", "Peacock", "Harbour", "Summit", "Meadow"];
        var temporary = $"{words[RandomNumberGenerator.GetInt32(words.Length)]}-{RandomNumberGenerator.GetInt32(1000, 10000)}!";
        await users.UpdatePasswordHashAsync(user.UserId, hasher.HashPassword(user, temporary));
        await admin.AddActivityAsync(new AdminActivity
        {
            AdminUserId = adminUserId, ClientId = clientId, Action = AdminActions.Note, CreatedAt = Now,
            Details = "Reset the client's password and gave them a temporary one (the simulator sends no email).",
        });
        return (ServiceResult.Ok, temporary);
    }

    public ClaimsPrincipal CreatePrincipal(User user, int? clientId)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.RoleName),
        ];
        if (clientId is not null) claims.Add(new Claim(AppClaims.ClientId, clientId.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }
}
