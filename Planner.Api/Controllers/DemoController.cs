// Visitor lifecycle boundary. The ordinary account API remains password-based; demo principals are
// issued only after an atomic seed, with ownership and expiry checked on every subsequent request.
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Data.SqlClient;
using Planner.Identity.Demos;

namespace Planner.Api.Controllers;

/// <summary>Starts, inspects and ends isolated temporary visitor planners.</summary>
[ApiController, Route("api/demo")]
public sealed class DemoController(IDemoSessionStore sessions, DemoOptions options, ILogger<DemoController> logger) : ControllerBase
{
    /// <summary>Creates one seeded planner per random form intent; retries return that same planner.</summary>
    [AllowAnonymous, HttpPost("start"), EnableRateLimiting("demo-start")]
    public async Task<IActionResult> Start(StartRequest input, CancellationToken token)
    {
        if (!options.Enabled) return NotFound();
        if (User.Identity?.IsAuthenticated == true)
        {
            if (!DemoTicket.IsDemo(User)) return Conflict(new { detail = "Sign out before starting a demo." });
            // A repeated click while a demo is already open resumes it; restart is explicit.
            return Ok(new { started = true });
        }
        if (input.CreationToken == Guid.Empty) return BadRequest(new { detail = "Reload before starting a demo." });
        return await Provision(input, false, token);
    }

    /// <summary>Replaces only this visitor's planner, atomically preserving it if seeding fails.</summary>
    [HttpPost("restart"),EnableRateLimiting("demo-start")]
    public async Task<IActionResult> Restart(StartRequest input,CancellationToken token)
    {
        if(!options.Enabled)return NotFound();
        if(!DemoTicket.TryRead(User,out _,out _))return Unauthorized();
        if(input.CreationToken==Guid.Empty)return BadRequest();
        return await Provision(input,true,token);
    }

    private async Task<IActionResult> Provision(StartRequest input,bool restart,CancellationToken token)
    {
        try
        {
            DemoTicket.TryRead(User,out var previous,out var owner);
            var session = restart ? await sessions.RestartAsync(input.CreationToken,previous,owner,token)
                : await sessions.StartAsync(input.CreationToken, token);
            await DemoAuthentication.SignInAsync(HttpContext, session);
            return Ok(new { started = true });
        }
        catch (SqlException error) when (error.Number is 51050 or 51051)
        { return StatusCode(error.Number == 51050 ? 503 : 409, new { detail = error.Number == 51050 ? "The demo is busy. Try again shortly." : "This demo has ended. Start a new demo.", code=error.Number==51051?"demo-expired":"demo-busy" }); }
        catch (SqlException error)
        {
            logger.LogWarning("Demo start failed (SQL {Number}); no session was issued.", error.Number);
            return StatusCode(503, new { detail = "The demo is unavailable. Please try again shortly." });
        }
        catch (Exception error) when(error is TimeoutException or IOException)
        {
            logger.LogWarning("Demo provisioning failed ({ErrorType}); its original intent can be retried.",error.GetType().Name);
            return StatusCode(503,new{detail="The demo is temporarily unavailable. Try again shortly."});
        }
    }

    /// <summary>Reports deadlines without extending inactivity.</summary>
    [HttpGet("status")]
    public IActionResult Status() => !options.Enabled ? NotFound() :
        HttpContext.Items[DemoTicket.ContextKey] is DemoSession session
            ? Ok(new { session.EndsAtUtc, session.ExpiresAtUtc, options.IdleMinutes }) : Unauthorized();

    /// <summary>Records real browser interaction; it cannot extend the absolute lifetime.</summary>
    [HttpPost("activity")]
    public async Task<IActionResult> Activity(CancellationToken token)
    {
        if (!options.Enabled) return NotFound();
        if (!DemoTicket.TryRead(User, out var id, out var owner)) return Unauthorized();
        var session = await sessions.ReadAsync(id, owner, true, token);
        return session is null ? Unauthorized() : Ok(new { session.EndsAtUtc, session.ExpiresAtUtc, options.IdleMinutes });
    }

    /// <summary>Revokes the current demo before clearing its cookie; expired-cookie logout is safe.</summary>
    [AllowAnonymous, HttpPost("end")]
    public async Task<IActionResult> End(CancellationToken token)
    {
        if (!options.Enabled) return NotFound();
        if (User.Identity?.IsAuthenticated == true && !DemoTicket.IsDemo(User)) return Conflict();
        if (DemoTicket.TryRead(User, out var id, out var owner)) await sessions.EndAsync(id, owner, token);
        await HttpContext.SignOutAsync(IdentityConstants.ApplicationScheme);
        return Ok(new { ended = true });
    }

    /// <summary>Random, per-form capability used only for idempotent anonymous provisioning.</summary>
    public sealed record StartRequest(Guid CreationToken);
}
