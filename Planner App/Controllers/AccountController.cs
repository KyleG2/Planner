// Planner App/Controllers/AccountController.cs
// MVC request/page boundary for sign-in and sign-out. Calls the API through the registered client;
// Razor views and feature JavaScript handle the browser UI.

using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for sign-in and sign-out.
/// </summary>
public sealed class AccountController(Planner_App.Clients.AccountApiClient accounts, Planner.Identity.Demos.DemoOptions demoOptions) : Controller
{
    /// <summary>
    /// Shows the login form or redirects an already authenticated user to a safe local destination.
    /// </summary>
    [AllowAnonymous, HttpGet]
    public IActionResult Login(string? returnUrl,bool reauthenticate=false)
    {
        if(demoOptions.Enabled)return RedirectToAction("Index","Demo");
        if (!reauthenticate && User.Identity?.IsAuthenticated == true) return LocalRedirect(SafeReturn(returnUrl));
        ViewData["PlannerReauth"]=reauthenticate;
        return View(new LoginInput { ReturnUrl = SafeReturn(returnUrl), Reauthenticate=reauthenticate });
    }

    /// <summary>
    /// Delegates credential verification/lockout to the API and redirects only to a safe local destination,
    /// using a generic failure response.
    /// </summary>
    [AllowAnonymous, HttpPost, EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginInput input)
    {
        if(demoOptions.Enabled)return RedirectToAction("Index","Demo");
        ViewData["PlannerReauth"]=input.Reauthenticate;
        input.ReturnUrl = SafeReturn(input.ReturnUrl);
        if (!ModelState.IsValid) return View(input);
        try
        {
            if(await accounts.LoginAsync(input.Username.Trim(),input.Password,HttpContext.RequestAborted))
                return LocalRedirect(input.ReturnUrl);
        }
        catch(HttpRequestException)
        { ModelState.AddModelError("","The sign-in service is unavailable. Please try again shortly."); }
        ModelState.AddModelError("", "Unable to sign in. Check your username and password, or wait a while before trying again.");
        input.Password = "";
        ModelState.Remove(nameof(LoginInput.Password));
        return View(input);
    }

    /// <summary>
    /// Signs out the current account and redirects to the login page.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Logout()
    {
        if(!await accounts.LogoutAsync(HttpContext.RequestAborted)) return StatusCode(401,"Sign in again before signing out.");
        // The website validates and renews the same cookie independently of the API. Sign out on
        // this host too, so its cookie middleware cannot reissue the session on the redirect.
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return RedirectToAction(nameof(Login));
    }
    /// <summary>
    /// Returns a forbidden response for an authenticated account without access.
    /// </summary>
    [AllowAnonymous, HttpGet] public IActionResult Denied() => StatusCode(403, "You do not have access to this page.");
    /// <summary>
    /// Restricts the post-login destination to a local URL, falling back to the home page.
    /// </summary>
    private string SafeReturn(string? url) => Url.IsLocalUrl(url) ? url! : "/";

    /// <summary>
    /// Validated login form values plus a local return destination; the password is cleared before
    /// redisplaying a failed login.
    /// </summary>
    public sealed class LoginInput
    {
        public bool Reauthenticate {get;set;}
        [Required, StringLength(256)] public string Username { get; set; } = "";
        [Required, StringLength(256), DataType(DataType.Password)] public string Password { get; set; } = "";
        public string ReturnUrl { get; set; } = "/";
    }
}

