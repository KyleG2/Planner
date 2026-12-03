// Reusable cookie-authentication boundary. Clients obtain antiforgery first, then submit credentials.
// No registration, password reset or arbitrary account-management endpoints are exposed.
using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Planner.Identity;

namespace Planner.Api.Controllers;

/// <summary>Validates credentials once for MVC and other cookie-based clients.</summary>
[ApiController, Route("api/account")]
public sealed class AccountController(UserManager<PlannerUser> users, SignInManager<PlannerUser> signIn, Planner.Identity.Demos.DemoOptions demoOptions) : ControllerBase
{
    private static readonly string DummyHash = new PasswordHasher<PlannerUser>().HashPassword(new PlannerUser(),Guid.NewGuid().ToString("N"));
    /// <summary>Issues the cookie/token pair required for anonymous login and authenticated writes.</summary>
    [AllowAnonymous,HttpGet("antiforgery")]
    public IActionResult Antiforgery([FromServices] IAntiforgery antiforgery) =>
        Ok(new { requestToken=antiforgery.GetAndStoreTokens(HttpContext).RequestToken });
    /// <summary>Performs generic-failure, enabled-account, password and lockout checks before issuing a session.</summary>
    [AllowAnonymous,HttpPost("login"),EnableRateLimiting("login")]
    public async Task<IActionResult> Login(LoginRequest input)
    {
        // A public demo deployment has no reusable accounts. Keep its anonymous entry separate
        // from the normal password endpoint, including if account storage is misconfigured.
        if(demoOptions.Enabled)return NotFound();
        var user=await users.FindByNameAsync(input.Username.Trim());
        var result=user is { IsEnabled:true }
            ? await signIn.PasswordSignInAsync(user,input.Password,false,lockoutOnFailure:true)
            : Microsoft.AspNetCore.Identity.SignInResult.Failed;
        if(user is not { IsEnabled:true })
            _=users.PasswordHasher.VerifyHashedPassword(new PlannerUser(),DummyHash,input.Password);
        return result.Succeeded ? Ok(new { signedIn=true }) : Unauthorized(new ProblemDetails {
            Status=401,Detail="Unable to sign in. Check your username and password, or wait a while before trying again." });
    }
    /// <summary>Expires this client session; clients discard the issued account cookie.</summary>
    [HttpPost("logout")]
    public async Task<IActionResult> Logout([FromServices] Planner.Identity.Demos.IDemoSessionStore demos)
    {
        if(Planner.Identity.Demos.DemoTicket.TryRead(User,out var session,out var owner))
            await demos.EndAsync(session,owner,HttpContext.RequestAborted);
        await signIn.SignOutAsync();return Ok(new { signedOut=true });
    }
    /// <summary>Minimal reusable credential contract; return navigation belongs to each client.</summary>
    public sealed record LoginRequest([Required,StringLength(256)] string Username,[Required,StringLength(256)] string Password);
}
