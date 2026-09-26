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
    Task<AuthResult> SignInAsync(string email, string password);
    ClaimsPrincipal CreatePrincipal(User user, int? clientId);
}

public record AuthResult(bool Succeeded, string? Error = null, User? User = null, int? ClientId = null);

public static class AppClaims
{
    public const string ClientId = "aiw:client_id";
}

public static class ClaimsPrincipalExtensions
{
    public static int? GetClientId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(AppClaims.ClientId), out var id) ? id : null;

    public static int GetUserId(this ClaimsPrincipal principal) =>
        int.TryParse(principal.FindFirstValue(ClaimTypes.NameIdentifier), out var id)
            ? id
            : throw new InvalidOperationException("The current user has no user id claim.");
}

/// <summary>Registration and credential checks. Cookie sign-in itself happens in AccountController.</summary>
public sealed class AuthenticationService(IUserRepository users, IClientRepository clients, IPasswordHasher<User> hasher) : IAuthService
{
    // One message for both unknown email and wrong password, so the form can't be used to discover accounts.
    private const string InvalidCredentials = "Email or password is incorrect.";

    private static readonly Lazy<string> DummyHash = new(() => new PasswordHasher<User>().HashPassword(new User(), Guid.NewGuid().ToString()));

    public async Task<AuthResult> RegisterAsync(RegistrationViewModel model)
    {
        var email = Normalise(model.Email);
        if (await users.GetByEmailAsync(email) is not null)
            return new AuthResult(false, "An account with this email already exists.");

        var hash = hasher.HashPassword(new User { Email = email }, model.Password);
        try
        {
            var (userId, clientId) = await users.RegisterClientAsync(email, hash, model.FullName.Trim(), model.Mobile.Trim());
            return new AuthResult(true, User: await users.GetByIdAsync(userId), ClientId: clientId);
        }
        catch (DuplicateValueException ex)
        {
            return new AuthResult(false, ex.Message);
        }
    }

    public async Task<AuthResult> SignInAsync(string email, string password)
    {
        var user = await users.GetByEmailAsync(Normalise(email));
        if (user is null)
        {
            // Hash anyway so an unknown email takes as long as a wrong password.
            hasher.VerifyHashedPassword(new User(), DummyHash.Value, password);
            return new AuthResult(false, InvalidCredentials);
        }

        var verification = hasher.VerifyHashedPassword(user, user.PasswordHash, password);
        if (verification == PasswordVerificationResult.Failed) return new AuthResult(false, InvalidCredentials);
        if (!user.IsActive) return new AuthResult(false, "This account is disabled. Contact support.");

        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
            await users.UpdatePasswordHashAsync(user.UserId, hasher.HashPassword(user, password));
        await users.UpdateLastLoginAsync(user.UserId);

        var client = user.Role == Roles.Client ? await clients.GetByUserIdAsync(user.UserId) : null;
        return new AuthResult(true, User: user, ClientId: client?.ClientId);
    }

    public ClaimsPrincipal CreatePrincipal(User user, int? clientId)
    {
        List<Claim> claims =
        [
            new(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
        ];
        if (clientId is not null) claims.Add(new Claim(AppClaims.ClientId, clientId.Value.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private static string Normalise(string email) => email.Trim().ToLowerInvariant();
}
