// Planner App/Controllers/CardioController.cs
// MVC request/page boundary for cardio sessions. Calls the API through the registered client; Razor
// views and feature JavaScript handle the browser UI.

using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients;
using Planner_App.Infrastructure;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for cardio sessions.
/// </summary>
public sealed class CardioController(PlannerJsonClient client) : Controller
{
    /// <summary>
    /// Renders the cardio log shell with an optional existing session identity.
    /// </summary>
    [HttpGet] public IActionResult Log(int? id, string? returnUrl = null)
    {
        var backUrl = WorkoutNavigation.ReturnUrl(Url, returnUrl, Url.Action(nameof(Previous))!);
        ViewData["Id"] = id;
        ViewData["BackUrl"] = backUrl;
        ViewData["BackLabel"] = WorkoutNavigation.Label(backUrl);
        return View();
    }
    /// <summary>
    /// Renders the cardio history shell.
    /// </summary>
    [HttpGet] public IActionResult Previous() => View();
    /// <summary>
    /// Fetches one cardio session for browser-side rendering.
    /// </summary>
    [HttpGet] public Task<IActionResult> Data(int id, CancellationToken token) => Call($"api/cardio/{id}", null, token);
    /// <summary>
    /// Returns activity-filtered, paginated cardio history.
    /// </summary>
    [HttpGet] public Task<IActionResult> Search(string? activity, int? page, CancellationToken token) => Call($"api/cardio?activity={Uri.EscapeDataString(activity ?? "")}&page={page}", null, token);
    /// <summary>
    /// Forwards retry-safe cardio session creation to the API.
    /// </summary>
    [HttpPost] public Task<IActionResult> Start([FromBody] JsonElement input, CancellationToken token) => Call("api/cardio", input, token);
    /// <summary>
    /// Submits the versioned cardio values for validation and persistence.
    /// </summary>
    [HttpPost] public Task<IActionResult> Save(int id, [FromBody] JsonElement input, CancellationToken token) => Call($"api/cardio/{id}", input, token);
    /// <summary>
    /// Deletes the session using its displayed concurrency version.
    /// </summary>
    [HttpPost] public Task<IActionResult> Delete(int id, [FromBody] JsonElement input, CancellationToken token) => Call($"api/cardio/{id}/delete", input, token);
    /// <summary>
    /// Executes the API request and returns browser JSON while retaining API status and explaining an
    /// unconfirmed connection failure.
    /// </summary>
    private async Task<IActionResult> Call(string path, JsonElement? input, CancellationToken token)
    {
        try { return Json(await client.SendAsync(path, input, token)); }
        catch (HttpRequestException ex) { return StatusCode((int?)ex.StatusCode ?? 503, new { detail = ex.StatusCode is null ? "The service is unavailable. Reload to check your latest saved changes." : ex.Message }); }
    }
}
