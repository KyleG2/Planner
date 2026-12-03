// Planner App/Controllers/EntriesController.cs
// MVC request/page boundary for planning entries. Calls the API through the registered client; Razor
// views and feature JavaScript handle the browser UI.

using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Entries;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for planning entries.
/// </summary>
public sealed class EntriesController(PlannerEntryApiClient client, ILogger<EntriesController> logger) : Controller
{
    /// <summary>
    /// Returns planning dates and the calendar version needed by entry forms.
    /// </summary>
    [HttpGet] public Task<IActionResult> Context(CancellationToken token) => Run(() => client.GetAsync("/context", token));
    /// <summary>
    /// Loads a specific entry occurrence or reusable template for the browser.
    /// </summary>
    [HttpGet] public Task<IActionResult> Data(int id, DateOnly? date, bool template, CancellationToken token)
        => Run(() => client.GetAsync($"/{id}?date={date:yyyy-MM-dd}&template={template.ToString().ToLowerInvariant()}", token));
    /// <summary>
    /// Returns entry cards filtered by scope, dates and activity.
    /// </summary>
    [HttpGet] public Task<IActionResult> Search(CancellationToken token) => Run(() => client.GetAsync(Request.QueryString.Value ?? "", token));
    /// <summary>
    /// Returns expanded entry occurrences over the requested calendar range.
    /// </summary>
    [HttpGet] public Task<IActionResult> Calendar(DateOnly start, DateOnly end, CancellationToken token)
        => Run(() => client.GetAsync($"/calendar?start={start:yyyy-MM-dd}&end={end:yyyy-MM-dd}", token));
    /// <summary>
    /// Submits a versioned entry definition and returns its acknowledged identity.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Save(int? id, [FromBody] JsonElement body, CancellationToken token)
        => Write(() => client.PostAsync(id is null ? "" : $"/{id}", body, token));
    /// <summary>
    /// Applies a dated progress, attendance, scheduling or deletion action.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Action(int id, [FromBody] JsonElement body, CancellationToken token)
        => Write(() => client.PostAsync($"/{id}/actions", body, token));
    /// <summary>
    /// Executes the API request and returns browser JSON while retaining API status and explaining an
    /// unconfirmed connection failure.
    /// </summary>
    private async Task<IActionResult> Run(Func<Task<JsonElement>> action)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Check the dates and entry options." });
        try { return Json(await action()); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Forwards an entry mutation and returns JSON or an empty acknowledgement without hiding API
    /// failures.
    /// </summary>
    private async Task<IActionResult> Write(Func<Task<JsonElement?>> action)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Check the entry fields." });
        try { var result = await action(); return result is null ? NoContent() : Json(result); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Logs the failed API call and returns its known status or an unavailable response that asks the
    /// user to reload.
    /// </summary>
    private IActionResult Failure(Exception ex)
    {
        logger.LogWarning(ex, "Planner entry request failed");
        return StatusCode(ex is HttpRequestException { StatusCode: { } code } ? (int)code : 503,
            new { detail = ex is HttpRequestException { StatusCode: not null } ? ex.Message : "The connection was interrupted. Reload to check what was saved before trying again." });
    }
}
