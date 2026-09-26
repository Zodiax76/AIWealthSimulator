using System.Security.Claims;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Identity;

namespace AIWealthSimulator.Tests;

public class AuthenticationServiceTests
{
    private readonly InMemoryDb _db = new();
    private readonly PasswordHasher<User> _hasher = new();
    private AuthenticationService Sut(IPasswordHasher<User>? hasher = null) => new(_db, _db, hasher ?? _hasher);

    private static RegistrationViewModel Registration(string email = "priya@test.local") => new()
    {
        FullName = "Priya Sharma", Email = email, Mobile = "9876543210", Password = "Secret123", ConfirmPassword = "Secret123",
    };

    [Fact]
    public async Task Register_stores_a_password_hash_and_never_the_password()
    {
        var result = await Sut().RegisterAsync(Registration());

        Assert.True(result.Succeeded);
        var user = _db.Users.Single();
        Assert.NotEqual("Secret123", user.PasswordHash);
        Assert.Equal(PasswordVerificationResult.Success, _hasher.VerifyHashedPassword(user, user.PasswordHash, "Secret123"));
    }

    [Fact]
    public async Task Register_normalises_the_email_so_case_variants_count_as_the_same_account()
    {
        await Sut().RegisterAsync(Registration("Priya@Test.Local "));

        var second = await Sut().RegisterAsync(Registration("priya@test.local"));

        Assert.False(second.Succeeded);
        Assert.Equal("An account with this email already exists.", second.Error);
        Assert.Single(_db.Users);
    }

    [Fact]
    public async Task SignIn_with_the_right_password_returns_the_user_and_client()
    {
        await Sut().RegisterAsync(Registration());

        var result = await Sut().SignInAsync("PRIYA@test.local", "Secret123");

        Assert.True(result.Succeeded);
        Assert.Equal(_db.Clients.Single().ClientId, result.ClientId);
        Assert.NotNull(_db.Users.Single().LastLoginAt);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_get_the_same_message()
    {
        await Sut().RegisterAsync(Registration());

        var wrongPassword = await Sut().SignInAsync("priya@test.local", "nope");
        var unknownEmail = await Sut().SignInAsync("nobody@test.local", "Secret123");

        Assert.False(wrongPassword.Succeeded);
        Assert.Equal(wrongPassword.Error, unknownEmail.Error);
    }

    [Fact]
    public async Task A_disabled_account_cannot_sign_in()
    {
        await Sut().RegisterAsync(Registration());
        _db.Users.Single().IsActive = false;

        var result = await Sut().SignInAsync("priya@test.local", "Secret123");

        Assert.False(result.Succeeded);
        Assert.Equal("This account is disabled. Contact support.", result.Error);
    }

    [Fact]
    public async Task An_outdated_hash_is_upgraded_on_successful_sign_in()
    {
        await Sut().RegisterAsync(Registration());
        var old = _db.Users.Single().PasswordHash;

        await Sut(new RehashNeededHasher()).SignInAsync("priya@test.local", "Secret123");

        Assert.NotEqual(old, _db.Users.Single().PasswordHash);
    }

    [Fact]
    public void The_principal_carries_the_role_and_client_id()
    {
        var user = new User { UserId = 7, Email = "a@b.c", FullName = "A B", Role = Roles.Client };

        var principal = Sut().CreatePrincipal(user, 3);

        Assert.True(principal.IsInRole(Roles.Client));
        Assert.Equal("7", principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("3", principal.FindFirstValue(AppClaims.ClientId));
        Assert.Equal(3, principal.GetClientId());
    }

    private sealed class RehashNeededHasher : IPasswordHasher<User>
    {
        public string HashPassword(User user, string password) => "rehashed:" + password;
        public PasswordVerificationResult VerifyHashedPassword(User user, string hashedPassword, string providedPassword) =>
            PasswordVerificationResult.SuccessRehashNeeded;
    }
}
