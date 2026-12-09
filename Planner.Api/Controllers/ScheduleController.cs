// Planner.Api/Controllers/ScheduleController.cs
// HTTP API routes for calendar settings and occurrences. Binds transport values and delegates rules
// to Planner.Business; global filters handle antiforgery and dependent habit refresh.

using Microsoft.AspNetCore.Mvc;
using Planner.Api.Infrastructure;
using Planner.Business.Models.Schedule;
using Planner.Business.Services;

namespace Planner.Api.Controllers;

/// <summary>
/// Exposes HTTP API operations for calendar settings and occurrences.
/// </summary>
[ApiController]
[Route("api/schedule")]
public sealed class ScheduleController(ScheduleService schedule, BankHolidayRefresh bankHolidays) : ControllerBase
{
    /// <summary>
    /// Refreshes the holiday cache when due and returns the month with any refresh warning.
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<ScheduleView>> Get(int? year, int? month, CancellationToken cancellationToken, bool includeEstimates = false)
    {
        var warning = await bankHolidays.RefreshAsync(false, cancellationToken);
        var view = await schedule.GetAsync(year, month, cancellationToken, includeEstimates);
        return Ok(view with { BankHolidayWarning = warning ?? view.BankHolidayWarning });
    }

    /// <summary>
    /// Submits one versioned calendar edit.
    /// </summary>
    [HttpPost("edits")]
    public async Task<IActionResult> Edit(ScheduleEdit edit, CancellationToken cancellationToken)
    {
        await schedule.EditAsync(edit, cancellationToken);
        return NoContent();
    }

    /// <summary>
    /// Forces a validated holiday-cache refresh and returns any warning.
    /// </summary>
    [HttpPost("bank-holidays/refresh")]
    public async Task<IActionResult> Refresh(CancellationToken cancellationToken)
        => Ok(new { warning = await bankHolidays.RefreshAsync(true, cancellationToken) });
}
