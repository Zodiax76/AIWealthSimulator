using AIWealthSimulator.Models;
using AIWealthSimulator.Services;
using AIWealthSimulator.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AIWealthSimulator.Controllers;

public class AccountController(IAuthService auth) : Controller
{
    [HttpGet]
    public IActionResult Login(string? returnUrl = null) => View(new LoginViewModel { ReturnUrl = returnUrl });

    [HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid) return View(model);

        var result = await auth.SignInAsync(model.Email, model.Password);
        if (!result.Succeeded)
        {
            ModelState.AddModelError(string.Empty, result.Error!);
            return View(model);
        }

        await SignInCookieAsync(result, model.RememberMe);
        if (!string.IsNullOrEmpty(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)) return LocalRedirect(model.ReturnUrl);
        return result.User!.Role == Roles.Admin ? RedirectToAction("Index", "Admin") : RedirectToAction("Dashboard", "Client");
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
        TempData["Success"] = "Account created. Complete these six steps to start investing.";
        return RedirectToAction("Index", "Onboarding");
    }

    [HttpPost, Authorize]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return RedirectToAction("Index", "Home");
    }

    [HttpGet]
    public IActionResult AccessDenied() => View();

    private Task SignInCookieAsync(AuthResult result, bool persistent) =>
        HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            auth.CreatePrincipal(result.User!, result.ClientId),
            new AuthenticationProperties { IsPersistent = persistent });
}
