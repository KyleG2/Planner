// Planner App/Controllers/ScheduleController.cs
// MVC request/page boundary for calendar settings and occurrences. Calls the API through the
// registered client; Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Schedule;
using Planner_App.Models.Schedule;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for calendar settings and occurrences.
/// </summary>
public sealed class ScheduleController(ScheduleApiClient client, ILogger<ScheduleController> logger) : Controller
{
    /// <summary>
    /// Loads the selected month and composes the calendar view.
    /// </summary>
    public async Task<IActionResult> Index(int? year, int? month, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest("Choose a valid month and year.");
        try { return View(await client.GetAsync(year, month, cancellationToken)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Unavailable(ex); }
    }
    /// <summary>
    /// Loads the selected date's month and renders the calendar shell in day-detail mode.
    /// </summary>
    public async Task<IActionResult> Day(DateOnly date, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid || date.Year < 1900) return BadRequest("Choose a valid date.");
        try
        {
            var model = await client.GetAsync(date.Year, date.Month, cancellationToken);
            if (date > model.MaxDate) return BadRequest("Choose a date within the next 24 months.");
            ViewData["Day"] = date.ToString("yyyy-MM-dd");
            return View("Index", model);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Unavailable(ex); }
    }
    /// <summary>
    /// Loads a month snapshot for the calendar browser module.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Data(int? year, int? month, CancellationToken cancellationToken, bool includeEstimates = false)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Choose a valid month and year." });
        try { return Json(await client.GetAsync(year, month, cancellationToken, includeEstimates)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Submits one versioned calendar edit.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit([FromBody] ScheduleEditRequest edit, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Check the dates and schedule options." });
        try { await client.EditAsync(edit, cancellationToken); return NoContent(); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Forwards an explicit holiday-cache refresh and returns its warning if any.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> RefreshBankHolidays(CancellationToken cancellationToken)
    {
        try { return Json(new { warning = await client.RefreshAsync(cancellationToken) }); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Logs the failed API call and returns its known status or an unavailable response that asks the
    /// user to reload.
    /// </summary>
    private IActionResult Failure(Exception exception)
    {
        logger.LogWarning(exception, "Schedule request failed");
        return StatusCode(exception is HttpRequestException { StatusCode: { } status } ? (int)status : 503,
            new { detail = exception is HttpRequestException { StatusCode: not null } ? exception.Message
                : "The schedule service is unavailable. Reload to check whether your changes were saved before trying again." });
    }
    /// <summary>
    /// Logs the load failure and renders the feature unavailable view with an appropriate browser
    /// response.
    /// </summary>
    private IActionResult Unavailable(Exception exception)
    {
        logger.LogWarning(exception, "Schedule page could not be loaded");
        Response.StatusCode = exception is HttpRequestException { StatusCode: { } status } ? (int)status : 503;
        ViewData["Error"] = exception is HttpRequestException { StatusCode: not null } ? exception.Message
            : "The schedule service is unavailable. Check the API is running and publish the updated PlannerDb database, then reload.";
        return View("Unavailable");
    }
}
