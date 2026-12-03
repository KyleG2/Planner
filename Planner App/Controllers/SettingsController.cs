// Planner App/Controllers/SettingsController.cs
// MVC request/page boundary for calendar preferences. Calls the API through the registered client;
// Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Schedule;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for calendar preferences.
/// </summary>
public sealed class SettingsController(ScheduleApiClient client, ILogger<SettingsController> logger) : Controller
{
    /// <summary>
    /// Loads the current calendar settings and renders the preferences form.
    /// </summary>
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        try { return View(await client.GetAsync(null, null, cancellationToken)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Settings could not be loaded");
            Response.StatusCode = 503;
            ViewData["Error"] = "Settings could not be loaded. Check the API is running and publish the updated PlannerDb database, then reload.";
            return View("~/Views/Schedule/Unavailable.cshtml");
        }
    }
}
