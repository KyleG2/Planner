using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Planner.Api.Infrastructure;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.Identity.Demos;

namespace Planner.Api.Controllers;

[Authorize, ApiController, Route("api/reminders")]
public sealed class RemindersController(ReminderStore store, IPlannerOwner owner, ReminderProjection projection,
    DayPlanService days, ReminderSender sender, TimeProvider clock) : ControllerBase
{
    public sealed record Command(string Action, string? Endpoint, string? P256dh, string? Auth,
        string? Kind, int Id, DateOnly? Date, TimeOnly? Time, bool? HideDetails = null,
        string Mode = "whole", int? Before = null, bool IncludeStart = false,
        ItemReminder[]? Items = null, bool Future = false, DateOnly? Target = null);

    [HttpGet]
    public IActionResult Read()
    {
        Response.Headers.CacheControl = "no-store";
        if (!store.Enabled || DemoTicket.IsDemo(User)) return Ok(new { enabled = false });
        return Ok(store.Read(s => new {
            enabled = true, s.PublicKey, hideDetails = s.HideDetails.Contains(owner.Id),
            devices = s.Devices.Where(d => d.Owner == owner.Id).Select(d => d.Endpoint).ToArray(),
            rules = s.Rules.Where(r => r.Owner == owner.Id && (r.Future || r.Date == null || r.Date >= days.Today))
                .Select(r => new { r.Kind, r.Id, r.Date, r.Time, r.Mode, r.Before, r.IncludeStart, r.Items, r.Future }).ToArray()
        }));
    }

    [HttpPost]
    public async Task<IActionResult> Update(Command input, CancellationToken token)
    {
        if (!store.Enabled || DemoTicket.IsDemo(User)) return NotFound();
        if (input.Action == "privacy")
        {
            if (input.HideDetails is not bool hide) return BadRequest(new { detail = "Choose a privacy setting." });
            store.Change(s => hide ? s.HideDetails.Add(owner.Id) : s.HideDetails.Remove(owner.Id));
        }
        else if (input.Action is "subscribe" or "unsubscribe" or "test")
        {
            if (!Allowed(input.Endpoint) || !Key(input.P256dh,65) || !Key(input.Auth,16))
                return BadRequest(new { detail = "Unsupported push service or device keys." });
            var device = new BrowserDevice(owner.Id,input.Endpoint!,input.P256dh!,input.Auth!);
            if (input.Action == "test")
            {
                try
                {
                    if (!await sender.TestAsync(device,token))
                        return Conflict(new { detail = "This subscription is no longer active. Enable notifications again." });
                    return Ok(new { accepted = true });
                }
                catch (Exception) when (!token.IsCancellationRequested)
                {
                    return StatusCode(503,new { detail = "The push service could not accept the test. Please try again." });
                }
            }
            store.Change(s => {
                s.Devices.RemoveAll(d => d == device || (input.Action == "subscribe" && d.Endpoint == device.Endpoint));
                if (input.Action == "subscribe") s.Devices.Add(device);
                return true;
            });
        }
        else
        {
            var today = days.Today;
            var max = ScheduleRules.MaxDate(today);
            if (input.Action is not ("editor" or "preview" or "save" or "remove" or "inherit") ||
                input.Kind is not ("R" or "E") || input.Id <= 0 || input.Date < today || input.Date > max ||
                input.Target < today || input.Target > max || input.Future && !input.Date.HasValue ||
                input.Date.HasValue && input.Target.HasValue && input.Date != input.Target)
                return BadRequest(new { detail = "Choose a valid plan and date." });
            var start = input.Target ?? input.Date ?? today;
            var end = input.Target.HasValue || input.Date.HasValue ? start : max;
            var plan = (await projection.Load(input.Kind,input.Id,start,end,true,token)).Single();
            if (input.Action == "editor") return Ok(new {plan,today,max});
            var rule = input.Action is "remove" or "inherit"
                ? new Reminder(owner.Id,input.Kind,input.Id,input.Date,null,Future:input.Future)
                : new Reminder(owner.Id,input.Kind,input.Id,input.Date,input.Time,input.Mode,input.Before,
                    input.Mode!="whole" && input.IncludeStart,input.Mode=="selected" ? input.Items : null,input.Future);
            if (input.Action is "save" or "preview")
            {
                var error = ReminderSchedule.Validate(rule,plan);
                if (error != null) return BadRequest(new { detail = error });
                if (input.Action == "preview")
                {
                    var now=clock.GetUtcNow();
                    // An existing one-day exception still wins after a series edit.
                    var exception = rule.Future || rule.Date == null
                        ? store.Read(s => s.Rules.FirstOrDefault(r=>ReminderSchedule.SamePlan(r,rule) &&
                            !r.Future && r.Date==plan.Origin))
                        : null;
                    var overridden = exception != null;
                    var notices=ReminderSchedule.Expand(plan,exception ?? rule).Select(n=>new {
                        n.Slot,n.Title,n.Body,n.Count,past=ReminderSchedule.Instant(n.Slot).AddMinutes(1)<=now
                    }).ToArray();
                    return Ok(new { plan.Origin,plan.Scheduled,plan.Completed,overridden,notices });
                }
            }
            store.Change(s => {
                ReminderSchedule.Save(s.Rules,rule,input.Action=="inherit");
                // Retain dated exceptions through the maximum overnight span.
                s.Rules.RemoveAll(r=>!r.Future && r.Date<today.AddDays(-31));
                return true;
            });
        }
        return Read();
    }

    public static bool Allowed(string? endpoint) =>
        endpoint is { Length: <= 4096 } && Uri.TryCreate(endpoint,UriKind.Absolute,out var uri) &&
        uri.Scheme == "https" && uri.IsDefaultPort && uri.UserInfo == "" && uri.Fragment == "" &&
        (uri.IdnHost is "fcm.googleapis.com" or "updates.push.services.mozilla.com" or "web.push.apple.com" ||
         uri.IdnHost.EndsWith(".notify.windows.com",StringComparison.OrdinalIgnoreCase));

    private static bool Key(string? value,int size)
    {
        if (value is null || value.Length > 100) return false;
        try { return WebEncoders.Base64UrlDecode(value).Length == size; }
        catch (FormatException) { return false; }
    }
}
