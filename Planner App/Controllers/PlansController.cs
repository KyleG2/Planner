// Planner App/Controllers/PlansController.cs
// MVC request/page boundary for daily plans and timing trees. Calls the API through the registered
// client; Razor views and feature JavaScript handle the browser UI.

using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients;

namespace Planner_App.Controllers;

/// <summary>
/// Serves MVC pages and browser requests for daily plans and timing trees.
/// </summary>
public sealed class PlansController(PlannerJsonClient client, ILogger<PlansController> logger) : Controller
{
    /// <summary>
    /// Returns or renders the combined daily plan for the selected date.
    /// </summary>
    [HttpGet] public IActionResult Day() => View();
    /// <summary>
    /// Loads the daily plan cards and completion/lock metadata for the browser.
    /// </summary>
    [HttpGet] public Task<IActionResult> Data(DateOnly? date, CancellationToken token) => Run($"api/plans/day?date={date:yyyy-MM-dd}", null, token);
    /// <summary>
    /// Returns the expanded timing tree and both versions for a routine or list.
    /// </summary>
    [HttpGet] public Task<IActionResult> Timing(string kind, int id, CancellationToken token) => Run($"api/plans/timing/{kind}/{id}", null, token);
    /// <summary>
    /// Submits a timing/order edit and returns a saved tree or a conflict-shift preview.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Edit(string kind, int id, [FromBody] JsonElement body, CancellationToken token) => Run($"api/plans/timing/{kind}/{id}", body, token);
    /// <summary>
    /// Applies a daily-plan completion choice after revalidating the displayed item.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Check([FromBody] JsonElement body, CancellationToken token) => Run("api/plans/check", body, token);
    /// <summary>
    /// Opens or creates the workout associated with a validated daily-plan card.
    /// </summary>
    [HttpPost, ValidateAntiForgeryToken] public Task<IActionResult> Workout([FromBody] JsonElement body, CancellationToken token) => Run("api/plans/workout", body, token);
    /// <summary>
    /// Executes the API request and returns browser JSON while retaining API status and explaining an
    /// unconfirmed connection failure.
    /// </summary>
    /// <summary>Loads the owned permanent list and its dated links.</summary>
    [HttpGet] public Task<IActionResult> Assignment(string kind,int id,CancellationToken token)=>Run($"api/plans/assignment/{kind}/{id}",null,token);
    [HttpPost,ValidateAntiForgeryToken] public Task<IActionResult> SaveAssignment([FromBody]JsonElement body,CancellationToken token)=>Run("api/plans/assignment",body,token);
    [HttpPost,ValidateAntiForgeryToken] public Task<IActionResult> Rename([FromBody]JsonElement body,CancellationToken token)=>Run("api/plans/rename",body,token);
    [HttpGet]public Task<IActionResult> ListDates(int id,CancellationToken token)=>Run("api/plans/list-dates/"+id,null,token);
    /// <summary>Schedules or removes one dated link without editing list contents.</summary>
    [HttpPost]public Task<IActionResult> ListDate([FromBody]JsonElement body,CancellationToken token)=>Run("api/plans/list-date",body,token);
    /// <summary>Retires a source under the explicit history scope.</summary>
    [HttpPost]public Task<IActionResult> Retire([FromBody]JsonElement body,CancellationToken token)=>Run("api/plans/retire",body,token);
    /// <summary>Moves or copies one appointment occurrence.</summary>
    [HttpPost]public Task<IActionResult> Transfer([FromBody]JsonElement body,CancellationToken token)=>Run("api/plans/transfer",body,token);
    [HttpGet,ResponseCache(NoStore=true,Location=ResponseCacheLocation.None)]
    public Task<IActionResult> Reminders(CancellationToken token)=>Run("api/reminders",null,token);
    [HttpPost,ValidateAntiForgeryToken]
    public Task<IActionResult> UpdateReminder([FromBody]JsonElement body,CancellationToken token)=>Run("api/reminders",body,token);
    private async Task<IActionResult> Run(string path, JsonElement? body, CancellationToken token)
    {
        if (!ModelState.IsValid) return BadRequest(new { detail = "Check the date and item times." });
        try { return Json(await client.SendAsync(path, body, token)); }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            logger.LogWarning(ex, "Day plan request failed");
            return StatusCode(ex is HttpRequestException { StatusCode: {} code } ? (int)code : 503, new { detail = ex is HttpRequestException { StatusCode: not null } ? ex.Message : "The connection was interrupted. Reload to check your changes." });
        }
    }
}
