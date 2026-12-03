// Planner App/Controllers/HabitsController.cs
// MVC request/page boundary for habit trackers and templates. Calls the API through the registered
// client; Razor views and feature JavaScript handle the browser UI.

using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for habit trackers and templates.
/// </summary>
public sealed class HabitsController(PlannerJsonClient client) : Controller
{
    /// <summary>
    /// Renders the monthly tracker shell in recording mode.
    /// </summary>
    [HttpGet] public IActionResult Log() => View("Tracker", false);
    /// <summary>
    /// Redirects a legacy template link to its archived preview in the monthly tracker.
    /// </summary>
    [HttpGet] public IActionResult Template(Guid? id) => RedirectToAction(nameof(Log), new { legacy = id?.ToString() ?? "all" });
    /// <summary>
    /// Redirects the retired template library to retained sources within the monthly tracker.
    /// </summary>
    [HttpGet] public IActionResult Templates() => RedirectToAction(nameof(Log), new { legacy = "all" });
    /// <summary>
    /// Loads or prepares a monthly tracker using the browser-supplied time zone.
    /// </summary>
    [HttpGet] public Task<IActionResult> Month(int year, int month, string timeZoneId, CancellationToken token) => Call($"api/habits/month?year={year}&month={month}&timeZoneId={Uri.EscapeDataString(timeZoneId ?? "")}", null, token);
    /// <summary>
    /// Fetches one tracker or template for browser-side rendering.
    /// </summary>
    [HttpGet] public Task<IActionResult> Data(Guid id, CancellationToken token) => Call($"api/habits/{id}", null, token);
    /// <summary>
    /// Returns a title-filtered page of habit templates.
    /// </summary>
    [HttpGet] public Task<IActionResult> Search(string? name, int page = 1, CancellationToken token = default) => Call($"api/habits/templates?name={Uri.EscapeDataString(name ?? "")}&page={page}", null, token);
    /// <summary>
    /// Lists earlier monthly setups and retained legacy templates without writing records.
    /// </summary>
    [HttpGet] public Task<IActionResult> SetupSources(int year, int month, CancellationToken token) => Call($"api/habits/setup-sources?year={year}&month={month}", null, token);
    /// <summary>Returns account-owned sources for habit conditions.</summary>
    [HttpGet] public Task<IActionResult> Options(CancellationToken token) => Call("api/habits/options", null, token);
    /// <summary>
    /// Saves versioned habit definitions or imports a template into an empty tracker.
    /// </summary>
    [HttpPost] public Task<IActionResult> Save([FromBody] JsonElement input, CancellationToken token) => Call("api/habits", input, token);
    /// <summary>
    /// Saves one explicit habit value with the displayed book and record versions.
    /// </summary>
    [HttpPost] public Task<IActionResult> Record(Guid id, [FromBody] JsonElement input, CancellationToken token) => Call($"api/habits/{id}/record", input, token);
    /// <summary>
    /// Deletes an independent template using its displayed version.
    /// </summary>
    [HttpPost] public Task<IActionResult> Delete(Guid id, [FromBody] JsonElement input, CancellationToken token) => Call($"api/habits/{id}/delete", input, token);
    /// <summary>
    /// Executes the API request and returns browser JSON while retaining API status and explaining an
    /// unconfirmed connection failure.
    /// </summary>
    private async Task<IActionResult> Call(string path, JsonElement? input, CancellationToken token)
    {
        try { return Json(await client.SendAsync(path, input, token)); }
        catch (HttpRequestException ex) { return StatusCode((int?)ex.StatusCode ?? 503, new { detail = ex.StatusCode is null ? "The habit service is unavailable. Reload before trying again." : ex.Message }); }
    }
}
