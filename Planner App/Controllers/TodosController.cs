// Planner App/Controllers/TodosController.cs
// MVC request/page boundary for to-do lists and single tasks. Calls the API through the registered
// client; Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Entries;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for to-do lists and single tasks.
/// </summary>
public sealed class TodosController(PlannerEntryApiClient client, ILogger<TodosController> logger) : Controller
{
    /// <summary>
    /// Renders a to-do creation form with the current calendar context and optional initial type.
    /// </summary>
    public async Task<IActionResult> Create(string? type, CancellationToken token)
    {
        if (type is not (null or "S" or "T" or "O" or "R" or "P")) return BadRequest("Choose a to-do type.");
        try { ViewData["Type"] = type; return View(await client.GetAsync("/context", token)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Renders the to-do library with the context needed by its browser-side search.
    /// </summary>
    public async Task<IActionResult> Search(CancellationToken token)
    {
        try { return View(await client.GetAsync(Request.QueryString.Value ?? "", token)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Loads an occurrence or reusable template and supplies a validated local return destination.
    /// </summary>
    public async Task<IActionResult> Details(int id, DateOnly? date, bool template, string? returnUrl, CancellationToken token)
    {
        if (!ModelState.IsValid || id < 1) return BadRequest("Choose a valid to-do and date.");
        try
        {
            var model = await client.GetAsync($"/{id}?date={date:yyyy-MM-dd}&template={template.ToString().ToLowerInvariant()}", token);
            if (model.GetProperty("entry").GetProperty("type").GetString() is "A") return RedirectToAction("Index", "Schedule");
            ViewData["Back"] = Url.IsLocalUrl(returnUrl) && (returnUrl!.StartsWith("/Plans/Day", StringComparison.OrdinalIgnoreCase) || returnUrl.StartsWith("/Todos/Search", StringComparison.OrdinalIgnoreCase) || returnUrl.StartsWith("/Todos/Create", StringComparison.OrdinalIgnoreCase) || returnUrl.StartsWith("/Schedule", StringComparison.OrdinalIgnoreCase)) ? returnUrl : "/Todos/Search";
            return View(model);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex); }
    }
    /// <summary>
    /// Logs the failed page load and renders the unavailable view with the API status or a 503.
    /// </summary>
    private IActionResult Failure(Exception ex)
    {
        logger.LogWarning(ex, "To-do page failed");
        Response.StatusCode = ex is HttpRequestException { StatusCode: { } code } ? (int)code : 503;
        ViewData["Error"] = ex is HttpRequestException { StatusCode: not null } ? ex.Message : "The planner service is unavailable. Check that the database upgrade has been applied.";
        return View("Unavailable");
    }
}
