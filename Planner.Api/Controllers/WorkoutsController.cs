// Planner.Api/Controllers/WorkoutsController.cs
// HTTP API routes for strength workouts. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Business.Models.Workouts;
using Planner.Business.Services;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for strength workouts.
/// </summary>
[ApiController, Route("api/workouts")]
public sealed class WorkoutsController(WorkoutService workouts) : ControllerBase
{
    /// <summary>
    /// Deletes a strength log using its displayed concurrency version.
    /// </summary>
    [HttpPost("{id:int}/delete")]
    public async Task<IActionResult> Delete(int id, DeleteWorkoutRequest request, CancellationToken cancellationToken)
    {
        await workouts.DeleteAsync(id, request.ExpectedVersion, cancellationToken);
        return Ok(new { deleted = true });
    }
    /// <summary>
    /// Deletion request carrying the displayed version so a stale page cannot remove newer data.
    /// </summary>
    public sealed record DeleteWorkoutRequest(string ExpectedVersion);
    /// <summary>
    /// Returns the exercise catalogue and gym-routine choices.
    /// </summary>
    [HttpGet("options")]
    public async Task<IActionResult> Options(CancellationToken cancellationToken) => Ok(await workouts.OptionsAsync(cancellationToken));
    /// <summary>
    /// Creates or resolves an account-owned catalogue exercise.
    /// </summary>
    [HttpPost("exercises")]
    public async Task<IActionResult> CreateExercise(ExerciseRequest request, CancellationToken cancellationToken)
        => Ok(new { id = await workouts.CreateExerciseAsync(request.Name, cancellationToken) });
    /// <summary>
    /// Creates or recovers a strength log from an optional template.
    /// </summary>
    [HttpPost]
    public async Task<IActionResult> Create(CreateWorkout request, CancellationToken cancellationToken)
        => Ok(await workouts.CreateAsync(request, cancellationToken));
    /// <summary>
    /// Returns a strength-log snapshot with local clock fields.
    /// </summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Get(int id, CancellationToken cancellationToken) => Ok(await workouts.GetAsync(id, cancellationToken));
    /// <summary>
    /// Saves the complete versioned strength snapshot and returns its acknowledged version.
    /// </summary>
    [HttpPost("{id:int}")]
    public async Task<IActionResult> Save(int id, SaveWorkout request, CancellationToken cancellationToken)
        => Ok(await workouts.SaveAsync(id, request, cancellationToken));
    /// <summary>
    /// Returns a filtered page of previous strength logs.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Search(string? name, int page = 1, CancellationToken cancellationToken = default)
        => Ok(await workouts.SearchAsync(name, page, cancellationToken));
    /// <summary>
    /// Returns exercise comparison columns and a page of historical workouts.
    /// </summary>
    [HttpGet("history")]
    public async Task<IActionResult> History([FromQuery] int[]? exerciseIds, int? routineId, int? page, CancellationToken cancellationToken)
        => Ok(await workouts.HistoryAsync(exerciseIds, routineId, page, cancellationToken));
    /// <summary>
    /// Name used to create or resolve an exercise in the current account's catalogue.
    /// </summary>
    public sealed record ExerciseRequest(string Name);
}
