// Planner.Api/Controllers/PlansController.cs
// HTTP API routes for daily plans and timing trees. Binds transport values and delegates rules to
// Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Business.Models.Plans;
using Planner.Business.Services;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for daily plans and timing trees.
/// </summary>
[ApiController, Route("api/plans")]
public sealed class PlansController(PlanTreeService trees, DayPlanService days, PlanFeatureService features) : ControllerBase
{
    /// <summary>
    /// Returns the expanded timing tree and both versions for a routine or list.
    /// </summary>
    [HttpGet("timing/{kind}/{id:int}")] public async Task<IActionResult> Timing(string kind, int id, CancellationToken token) => Ok(await trees.GetAsync(kind, id, token));
    /// <summary>
    /// Submits a timing/order edit and returns a saved tree or a conflict-shift preview.
    /// </summary>
    [HttpPost("timing/{kind}/{id:int}")] public async Task<IActionResult> Edit(string kind, int id, TimingEdit edit, CancellationToken token) => Ok(await trees.EditAsync(kind, id, edit, token));
    /// <summary>
    /// Returns or renders the combined daily plan for the selected date.
    /// </summary>
    [HttpGet("day")] public async Task<IActionResult> Day(DateOnly? date, CancellationToken token) => Ok(await days.GetAsync(date, token));
    /// <summary>
    /// Applies a daily-plan completion choice after revalidating the displayed item.
    /// </summary>
    [HttpPost("check")] public async Task<IActionResult> Check(DayPlanCheck input, CancellationToken token) { await days.CheckAsync(input, token); return Ok(new { saved = true }); }
    /// <summary>
    /// Opens or creates the workout associated with a validated daily-plan card.
    /// </summary>
    [HttpPost("workout")] public async Task<IActionResult> Workout(DayPlanCheck input, CancellationToken token) => Ok(new { id = await days.OpenWorkoutAsync(input, token) });

    /// <summary>Schedules or removes one compact ongoing-list link.</summary>
    [HttpGet("assignment/{kind}/{id:int}")] public async Task<IActionResult> Assignment(string kind,int id,CancellationToken token)=>Ok(await features.AssignmentAsync(kind,id,token));
    [HttpPost("assignment")] public async Task<IActionResult> SaveAssignment(SaveAssignment input,CancellationToken token)=>Ok(await features.SaveAssignmentAsync(input,token));
    [HttpPost("rename")] public async Task<IActionResult> Rename(RenameSource input,CancellationToken token)=>Ok(await features.RenameAsync(input,token));
    [HttpGet("list-dates/{id:int}")]public async Task<IActionResult> ListDates(int id,CancellationToken token)=>Ok(await features.ListDatesAsync(id,token));
    [HttpPost("list-date")]public async Task<IActionResult> ListDate(SchedulePermanentList input,CancellationToken token)=>Ok(await features.ScheduleAsync(input,token));
    /// <summary>Deletes a source using the explicitly chosen history scope.</summary>
    [HttpPost("retire")]public async Task<IActionResult> Retire(RetirePlan input,CancellationToken token)=>Ok(await features.RetireAsync(input,token));
    /// <summary>Moves or copies one occurrence without moving its repeating series.</summary>
    [HttpPost("transfer")]public async Task<IActionResult> Transfer(TransferAppointment input,CancellationToken token)=>Ok(await features.TransferAsync(input,token));
}
