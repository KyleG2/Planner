// Planner.Api/Controllers/HabitsController.cs
// HTTP API routes for habit trackers and templates. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Business.Services;
using Planner.DataAccess.Contracts.Habits;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for habit trackers and templates.
/// </summary>
[ApiController, Route("api/habits")]
public sealed class HabitsController(HabitService habits) : ControllerBase
{
    /// <summary>
    /// Loads or prepares a monthly tracker using the browser-supplied time zone.
    /// </summary>
    [HttpGet("month")] public async Task<IActionResult> Month(int year, int month, string timeZoneId, CancellationToken token) => Ok(await habits.MonthAsync(year, month, timeZoneId, token));
    /// <summary>
    /// Returns a refreshed tracker or template with its correction-window metadata.
    /// </summary>
    [HttpGet("{id:guid}")] public async Task<IActionResult> Get(Guid id, CancellationToken token) => Ok(await habits.GetAsync(id, token));
    /// <summary>
    /// Returns or renders the independent habit template library.
    /// </summary>
    [HttpGet("templates")] public async Task<IActionResult> Templates(string? name, int page = 1, CancellationToken token = default) => Ok(await habits.TemplatesAsync(name, page, token));
    /// <summary>
    /// Lists earlier monthly setups and retained legacy templates without writing records.
    /// </summary>
    [HttpGet("setup-sources")] public async Task<IActionResult> SetupSources(int year, int month, CancellationToken token) => Ok(await habits.SetupSourcesAsync(year,month,token));
    /// <summary>Returns account-owned sources for habit conditions.</summary>
    [HttpGet("options")] public async Task<IActionResult> Options(CancellationToken token) => Ok(await habits.OptionsAsync(token));
    /// <summary>
    /// Saves versioned habit definitions or imports a template into an empty tracker.
    /// </summary>
    [HttpPost] public async Task<IActionResult> Save(SaveHabitBook input, CancellationToken token) => Ok(await habits.SaveAsync(input, token));
    /// <summary>
    /// Saves one explicit habit value with the displayed book and record versions.
    /// </summary>
    [HttpPost("{id:guid}/record")] public async Task<IActionResult> Record(Guid id, SaveHabitRecord input, CancellationToken token) => Ok(await habits.RecordAsync(id, input, token));
    /// <summary>
    /// Deletes an independent template using its displayed version.
    /// </summary>
    [HttpPost("{id:guid}/delete")] public async Task<IActionResult> Delete(Guid id, DeleteHabitTemplate input, CancellationToken token) => Ok(new { deleted = await habits.DeleteTemplateAsync(id, input.ExpectedVersion, token) });
    /// <summary>
    /// Deletion request carrying the displayed version so a stale page cannot remove newer data.
    /// </summary>
    public sealed record DeleteHabitTemplate(string ExpectedVersion);
}
