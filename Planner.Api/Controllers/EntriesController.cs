// Planner.Api/Controllers/EntriesController.cs
// HTTP API routes for planning entries. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Business.Models.Entries;
using Planner.Business.Services;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for planning entries.
/// </summary>
[ApiController, Route("api/entries")]
public sealed class EntriesController(PlannerEntryService entries) : ControllerBase
{
    /// <summary>
    /// Returns planning dates and the calendar version needed by entry forms.
    /// </summary>
    [HttpGet("context")] public async Task<IActionResult> Context(CancellationToken token) => Ok(await entries.ContextAsync(token));
    /// <summary>
    /// Returns entry cards filtered by scope, dates and activity.
    /// </summary>
    [HttpGet] public async Task<IActionResult> Search(string? name, string? type, bool active = true, DateOnly? start = null, DateOnly? end = null, int page = 1, string scope = "todos", CancellationToken token = default, string sort = "modified")
        => Ok(await entries.SearchAsync(name, type, active, start, end, page, scope, token, sort));
    /// <summary>
    /// Returns expanded entry occurrences over the requested calendar range.
    /// </summary>
    [HttpGet("calendar")] public async Task<IActionResult> Calendar(DateOnly start, DateOnly end, CancellationToken token) => Ok(await entries.CalendarAsync(start, end, token));
    /// <summary>
    /// Returns the requested entry occurrence or template projection.
    /// </summary>
    [HttpGet("{id:int}")] public async Task<IActionResult> Get(int id, DateOnly? date, bool template = false, CancellationToken token = default) => Ok(await entries.GetAsync(id, date, template, token));
    /// <summary>
    /// Creates or recovers an entry using its creation token and calendar version.
    /// </summary>
    [HttpPost] public async Task<IActionResult> Create(SaveEntry input, CancellationToken token) => Ok(new { id = await entries.SaveAsync(null, input, token) });
    /// <summary>
    /// Submits a versioned entry definition and returns its acknowledged identity.
    /// </summary>
    [HttpPost("{id:int}")] public async Task<IActionResult> Save(int id, SaveEntry input, CancellationToken token) => Ok(new { id = await entries.SaveAsync(id, input, token) });
    /// <summary>
    /// Applies a dated progress, attendance, scheduling or deletion action.
    /// </summary>
    [HttpPost("{id:int}/actions")] public async Task<IActionResult> Action(int id, EntryAction input, CancellationToken token) { await entries.ActionAsync(id, input, token); return NoContent(); }
}
