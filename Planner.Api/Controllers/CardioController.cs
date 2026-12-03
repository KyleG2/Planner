// Planner.Api/Controllers/CardioController.cs
// HTTP API routes for cardio sessions. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Business.Services;
using Planner.DataAccess.Contracts.Workouts;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for cardio sessions.
/// </summary>
[ApiController, Route("api/cardio")]
public sealed class CardioController(CardioService cardio) : ControllerBase
{
    /// <summary>
    /// Returns activity-filtered, paginated cardio history.
    /// </summary>
    [HttpGet] public async Task<IActionResult> Search(string? activity, int? page, CancellationToken token) => Ok(await cardio.SearchAsync(activity, page, token));
    /// <summary>
    /// Returns one cardio session from the business service.
    /// </summary>
    [HttpGet("{id:int}")] public async Task<IActionResult> Get(int id, CancellationToken token) => Ok(await cardio.GetAsync(id, token));
    /// <summary>
    /// Creates or recovers a cardio session from its creation token and browser time zone.
    /// </summary>
    [HttpPost] public async Task<IActionResult> Create(StartCardio input, CancellationToken token) => Ok(await cardio.CreateAsync(input.CreationToken, input.Activity, input.TimeZoneId, token));
    /// <summary>
    /// Submits the versioned cardio values for validation and persistence.
    /// </summary>
    [HttpPost("{id:int}")] public async Task<IActionResult> Save(int id, SaveCardio input, CancellationToken token) => Ok(await cardio.SaveAsync(id, input, token));
    /// <summary>
    /// Deletes the session using its displayed concurrency version.
    /// </summary>
    [HttpPost("{id:int}/delete")] public async Task<IActionResult> Delete(int id, DeleteCardio input, CancellationToken token)
    { await cardio.DeleteAsync(id, input.ExpectedVersion, token); return Ok(new { deleted = true }); }
    /// <summary>
    /// Retry-safe cardio creation request identifying activity and the browser's time zone.
    /// </summary>
    public sealed record StartCardio(Guid CreationToken, string Activity, string TimeZoneId);
    /// <summary>
    /// Deletion request carrying the displayed version so a stale page cannot remove newer data.
    /// </summary>
    public sealed record DeleteCardio(string ExpectedVersion);
}
