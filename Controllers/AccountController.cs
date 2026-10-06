using AIWealthSimulator.Data;
using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AIWealthSimulator.Controllers;

/// <summary>
/// Sign-in (a separate page for clients and for admins, brief §4), registration (onboarding step 1) and sign-out.
/// Passwords are checked by AuthenticationService; this controller only issues and clears the cookie.
/// </summary>
public class AccountController(IAuthService auth, IUserRepository users, IClientRepository clients) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => RedirectToAction(nameof(ClientLogin), new { returnUrl });

    [HttpGet]
    public IActionResult ClientLogin(string? returnUrl = null) => View("Login", new LoginViewModel { ReturnUrl = returnUrl, Role = Roles.Client });

    [HttpGet]
    public IActionResult AdminLogin(string? returnUrl = null) => View("Login", new LoginViewModel { ReturnUrl = returnUrl, Role = Roles.Admin });

    [HttpPost, EnableRateLimiting("login")]
    public Task<IActionResult> ClientLogin(LoginViewModel model) => SignInAsync(model, Roles.Client);

    [HttpPost, EnableRateLimiting("login")]
    public Task<IActionResult> AdminLogin(LoginViewModel model) => SignInAsync(model, Roles.Admin);

    private async Task<IActionResult> SignInAsync(LoginViewModel model, string role)
    {
        model.Role = role;   // the page decides the role, never a form field
        if (!ModelState.IsValid) return View("Login", model);

        var result = await auth.SignInAsync(model.Email, model.Password, role);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View("Login", model);
        }

        await SignInCookieAsync(result, model.RememberMe);
        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return role == Roles.Admin ? RedirectToAction("Index", "Admin") : RedirectToAction("Dashboard", "Client");
    }

    [HttpGet]
    public IActionResult Register() => View(new RegistrationViewModel());

    [HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Register(RegistrationViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var result = await auth.RegisterAsync(model);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(nameof(model.Email), result.Error!);
            return View(model);
        }

        await SignInCookieAsync(result, persistent: false);
        TempData["Success"] = $"Welcome, {result.User!.FullName}. Step 1 is done: now complete steps 2 to 7 to open your demo account.";
        return RedirectToAction("Kyc", "Onboarding");
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        TempData["Success"] = "You have signed out.";
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    /// <summary>The simulator sends no email, so a forgotten password is reset by operations (Admin/ResetPassword).</summary>
    [HttpGet]
    public IActionResult ForgotPassword() => View();

    /// <summary>Profile and settings: the account, the change-password form, and appearance and privacy choices (kept in the browser).</summary>
    [HttpGet, Authorize]
    public async Task<IActionResult> Profile() => await ProfileViewAsync(new ChangePasswordViewModel());

    [HttpPost, Authorize, EnableRateLimiting("login")]
    public async Task<IActionResult> ChangePassword([Bind(Prefix = "")] ChangePasswordViewModel model)
    {
        if (!ModelState.IsValid) return await ProfileViewAsync(model);
        var result = await auth.ChangePasswordAsync(User.GetUserId(), model.CurrentPassword, model.NewPassword);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return await ProfileViewAsync(model);
        }
        TempData["Success"] = "Password changed. Use the new one next time you sign in.";
        return RedirectToAction(nameof(Profile));
    }

    private async Task<IActionResult> ProfileViewAsync(ChangePasswordViewModel password)
    {
        var user = await users.GetByIdAsync(User.GetUserId());
        if (user is null) return NotFound();
        var clientId = User.GetClientId();
        return View("Profile", new ProfilePageViewModel
        {
            User = user,
            Client = clientId is { } id ? await clients.GetProfileAsync(id) : null,
            Password = new ChangePasswordViewModel { CurrentPassword = "", NewPassword = "", ConfirmNewPassword = "" },
        });
    }

    private Task SignInCookieAsync(AuthResult result, bool persistent) =>
        HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            auth.CreatePrincipal(result.User!, result.ClientId),
            new AuthenticationProperties { IsPersistent = persistent });
}
