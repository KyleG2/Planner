// Planner App/Controllers/WorkoutsController.cs
// MVC request/page boundary for strength workouts. Calls the API through the registered client;
// Razor views and feature JavaScript handle the browser UI.

using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients.Workouts;
using Planner_App.Models.Workouts;
using Planner_App.Infrastructure;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for strength workouts.
/// </summary>
public sealed class WorkoutsController(WorkoutApiClient client, ILogger<WorkoutsController> logger) : Controller
{
    /// <summary>
    /// Loads the strength log or redirects to cardio according to the requested or remembered workout
    /// kind.
    /// </summary>
    public async Task<IActionResult> Log(int? id, CancellationToken cancellationToken, string? kind = null, string? returnUrl = null)
    {
        if (id is null && CardioSelected(kind)) return RedirectToAction("Log", "Cardio", new { returnUrl });
        if (!ModelState.IsValid || id is < 1) return BadRequest("Choose a valid workout.");
        try
        {
            var backUrl = WorkoutNavigation.ReturnUrl(Url, returnUrl, Url.Action(nameof(Previous), new { kind = "strength" })!);
            ViewData["BackUrl"] = backUrl;
            ViewData["BackLabel"] = WorkoutNavigation.Label(backUrl);
            var options = await client.OptionsAsync(cancellationToken);
            return View(new WorkoutLogPage(options, id.HasValue ? await client.GetAsync(id.Value, cancellationToken) : null));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Unavailable(ex); }
    }
    /// <summary>
    /// Loads history options or redirects to cardio history according to the selected workout kind.
    /// </summary>
    public async Task<IActionResult> Previous(CancellationToken cancellationToken, string? kind = null)
    {
        if (CardioSelected(kind)) return RedirectToAction("Previous", "Cardio");
        try { return View(await client.OptionsAsync(cancellationToken)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Unavailable(ex); }
    }
    /// <summary>
    /// Returns the exercise catalogue and gym-routine choices.
    /// </summary>
    [HttpGet] public Task<IActionResult> Options(CancellationToken cancellationToken) => JsonCall(async () => await client.OptionsAsync(cancellationToken));
    /// <summary>
    /// Loads one strength-log snapshot for the browser editor.
    /// </summary>
    [HttpGet] public Task<IActionResult> Data(int id, CancellationToken cancellationToken) => JsonCall(async () => await client.GetAsync(id, cancellationToken));
    /// <summary>
    /// Returns a filtered page of previous strength logs.
    /// </summary>
    [HttpGet] public Task<IActionResult> Search(string? name, int page = 1, CancellationToken cancellationToken = default) => JsonCall(async () => await client.SearchAsync(name, page, cancellationToken));
    /// <summary>
    /// Forwards exercise or routine filters for the comparison table.
    /// </summary>
    [HttpGet] public Task<IActionResult> HistoryData([FromQuery] int[]? exerciseIds, int? routineId, int? page, CancellationToken cancellationToken) => JsonCall(async () => await client.HistoryAsync(exerciseIds, routineId, page, cancellationToken));
    /// <summary>
    /// Forwards retry-safe strength-workout creation.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Start([FromBody] CreateWorkoutRequest request, CancellationToken cancellationToken) => JsonCall(async () => await client.CreateAsync(request, cancellationToken));
    /// <summary>
    /// Saves the complete versioned strength snapshot and returns its acknowledged version.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Save(int id, [FromBody] SaveWorkoutRequest request, CancellationToken cancellationToken) => JsonCall(async () => await client.SaveAsync(id, request, cancellationToken));
    /// <summary>
    /// Creates or resolves an account-owned catalogue exercise.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> CreateExercise([FromBody] ExerciseRequest request, CancellationToken cancellationToken) => JsonCall(async () => await client.CreateExerciseAsync(request.Name, cancellationToken));
    /// <summary>
    /// Resolves the explicit workout kind or remembered browser preference.
    /// </summary>
    private bool CardioSelected(string? kind)
    {
        if (kind is "cardio" or "strength")
            Response.Cookies.Append("Planner.WorkoutKind", kind, new CookieOptions { HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, MaxAge = TimeSpan.FromDays(365) });
        return (kind ?? Request.Cookies["Planner.WorkoutKind"]) == "cardio";
    }
    /// <summary>
    /// Executes the API request and returns browser JSON while retaining API status and explaining an
    /// unconfirmed connection failure.
    /// </summary>
    private async Task<IActionResult> JsonCall(Func<Task<object>> action)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Check the workout fields and selected options." });
        try { return Json(await action()); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Workout request failed");
            return StatusCode(ex is HttpRequestException { StatusCode: { } status } ? (int)status : 503, new { detail = ex is HttpRequestException { StatusCode: not null } ? ex.Message : "The connection was interrupted. Reload to check which changes were saved before trying again." });
        }
    }
    /// <summary>
    /// Logs the load failure and renders the feature unavailable view with an appropriate browser
    /// response.
    /// </summary>
    private IActionResult Unavailable(Exception exception)
    {
        logger.LogWarning(exception, "Workout page could not be loaded");
        Response.StatusCode = exception is HttpRequestException { StatusCode: { } status } ? (int)status : 503;
        ViewData["Error"] = exception is HttpRequestException { StatusCode: not null } ? exception.Message : "The workout service is unavailable. Check the API and database are running and the workout database upgrade has been applied.";
        return View("Unavailable");
    }
    /// <summary>
    /// Deletes a strength log using its displayed concurrency version.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken]
    public Task<IActionResult> Delete(int id, [FromBody] DeleteWorkoutRequest request, CancellationToken cancellationToken)
        => JsonCall(async () => await client.DeleteAsync(id, request.ExpectedVersion, cancellationToken));
    /// <summary>
    /// Deletion request carrying the displayed version so a stale page cannot remove newer data.
    /// </summary>
    public sealed record DeleteWorkoutRequest(string ExpectedVersion);
    /// <summary>
    /// Name used to create or resolve an exercise in the current account's catalogue.
    /// </summary>
    public sealed record ExerciseRequest(string Name);
}
