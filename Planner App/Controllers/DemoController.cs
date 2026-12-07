// Public demo landing and explicit reset actions. The API owns provisioning and revocation; MVC
// supplies antiforgery-protected forms and relays its protected session cookie to the visitor.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Infrastructure;
using Microsoft.AspNetCore.DataProtection;

namespace Planner_App.Controllers;

/// <summary>Employer-friendly, account-free entry into a private temporary planner.</summary>
public sealed class DemoController(AccountApiClient accounts, PlannerJsonClient json, DemoOptions options, IDataProtectionProvider protection) : Controller
{
    [AllowAnonymous, HttpGet]
    public IActionResult Index(string? to = null)
    {
        if (!options.Enabled) return NotFound();
        var requested = DemoDestinations.TryFind(to, out var destination);
        if (requested && User.Identity?.IsAuthenticated == true && DemoTicket.IsDemo(User) && HttpContext.Items[DemoTicket.ContextKey] is DemoSession && Request.Query["ended"] != "true" && Request.Query["expired"] != "true" && Request.Query["retry"] != "true")
            return LocalRedirect(destination.Path);
        var intent=DemoIntentCookie.Read(HttpContext,protection);
        // After explicit expiry/end, a new intent is required. A failed start/restart instead
        // retains its original capability, so retry can recover the already committed planner.
        if(intent is null || Request.Query["ended"]=="true")
            intent=new(Guid.NewGuid(),null);
        DemoIntentCookie.Write(HttpContext,protection,intent);
        return View(new DemoInput{CreationToken=intent.CreationToken,Destination=requested ? destination.Key : null});
    }

    [AllowAnonymous, HttpPost, EnableRateLimiting("demo-start")]
    public async Task<IActionResult> Start(DemoInput input)
    {
        if (!options.Enabled) return NotFound();
        var destination = DemoDestinations.Resolve(input.Destination);
        input.Destination = destination.Key;
        if (User.Identity?.IsAuthenticated == true) return DemoTicket.IsDemo(User) ? LocalRedirect(destination.Path) : Conflict("Sign out before starting a demo.");
        if (!ModelState.IsValid || input.CreationToken == Guid.Empty) return BadRequest("Reload before starting a demo.");
        try
        {
            if (await accounts.DemoAsync("start", input.CreationToken, HttpContext.RequestAborted))
            { DemoIntentCookie.Clear(HttpContext); return LocalRedirect(destination.Path); }
            ModelState.AddModelError("", "Too many attempts. Wait a minute before trying again.");
        }
        catch (HttpRequestException error) when(error.StatusCode==System.Net.HttpStatusCode.Conflict)
        { DemoIntentCookie.Clear(HttpContext); return RedirectToAction(nameof(Index),new{expired="true",to=destination.Key}); }
        catch (HttpRequestException)
        { ModelState.AddModelError("", "The demo is unavailable or busy. Please try again shortly."); }
        return View("Index", input);
    }

    [HttpGet]
    public IActionResult Guide()
    {
        if (!options.Enabled) return NotFound();
        if (!DemoTicket.IsDemo(User)) return RedirectToAction(nameof(Index));
        return View();
    }

    [AllowAnonymous, HttpPost]
    public async Task<IActionResult> End()
    {
        if (!options.Enabled) return NotFound();
        if (User.Identity?.IsAuthenticated == true && !DemoTicket.IsDemo(User)) return Conflict();
        DemoIntentCookie.Clear(HttpContext);
        try
        {
            if (!await accounts.DemoAsync("end", Guid.Empty, HttpContext.RequestAborted))
                return RedirectToAction(nameof(Index),new{endRetry="true"});
        }
        catch (HttpRequestException) { return RedirectToAction(nameof(Index),new{endRetry="true"}); }
        DemoIntentCookie.Clear(HttpContext);
        return RedirectToAction(nameof(Index), new { ended = "true" });
    }

    [HttpGet]
    public IActionResult Restart()
    {
        if(!options.Enabled)return NotFound();
        if(!DemoTicket.TryRead(User,out var session,out _))return Conflict();
        var intent=DemoIntentCookie.Read(HttpContext,protection);
        if(intent?.PreviousSession!=session)intent=new(Guid.NewGuid(),session);
        DemoIntentCookie.Write(HttpContext,protection,intent);
        return View(new DemoInput{CreationToken=intent.CreationToken});
    }

    [HttpPost,EnableRateLimiting("demo-start")]
    public async Task<IActionResult> Restart(DemoInput input)
    {
        if (!options.Enabled) return NotFound();
        if (!DemoTicket.IsDemo(User)) return Conflict();
        if(!ModelState.IsValid || input.CreationToken==Guid.Empty)return BadRequest("Reload before restarting the demo.");
        try
        {
            if(await accounts.DemoAsync("restart",input.CreationToken,HttpContext.RequestAborted))
            { DemoIntentCookie.Clear(HttpContext); return LocalRedirect("/Plans/Day"); }
        }
        catch(HttpRequestException) { }
        // A fresh GET obtains the correct antiforgery identity if the backend committed but its
        // reply was lost. The protected intent lets the next start recover that exact planner.
        return RedirectToAction(nameof(Index),new {retry="true"});
    }

    [HttpGet]
    public Task<IActionResult> Status() => Relay("status", false);
    [HttpPost]
    public Task<IActionResult> Activity() => Relay("activity", true);

    private async Task<IActionResult> Relay(string action, bool post)
    {
        if (!options.Enabled) return NotFound();
        try { return Json(await json.SendAsync("api/demo/" + action, post ? System.Text.Json.JsonSerializer.SerializeToElement(new { }) : null, HttpContext.RequestAborted)); }
        catch (HttpRequestException error) { return StatusCode((int?)error.StatusCode ?? 503, new { detail = "The demo session could not be checked." }); }
    }

    /// <summary>One random intent remains stable when a failed start form is redisplayed.</summary>
    public sealed class DemoInput { [Microsoft.AspNetCore.Mvc.ModelBinding.BindRequired] public Guid CreationToken { get; set; } = Guid.NewGuid(); public string? Destination { get; set; } }
}
