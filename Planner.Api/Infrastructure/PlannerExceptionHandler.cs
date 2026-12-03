// Planner.Api/Infrastructure/PlannerExceptionHandler.cs
// Converts validation, locking and translated SQL failures into consistent HTTP problem responses.

using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Planner.DataAccess.Exceptions;

namespace Planner.Api.Infrastructure;

/// <summary>
/// Converts validation, locking and translated SQL failures into consistent HTTP problem responses.
/// </summary>
public sealed class PlannerExceptionHandler(ILogger<PlannerExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// Maps known validation and persistence categories to safe problem details, retaining original
    /// exceptions in server logs.
    /// </summary>
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
    {
        var (status, message) = exception switch
        {
            ArgumentException => (400, exception.Message),
            Planner.Business.Models.Entries.EntryLockedException => (423, exception.Message),
            PlannerDataException { Error: PlannerDataError.EntryLocked } => (423, "This occurrence is inactive and locked. Open the latest occurrence, or edit the reusable template for future dates."),
            PlannerDataException { Error: PlannerDataError.InvalidEntry } => (400, "Check the entry, its dates, recurrence and completion options. Confirm completion before locking the last item."),
            Planner.Business.Models.Workouts.WorkoutLockedException => (423, exception.Message),
            PlannerDataException { Error: PlannerDataError.WorkoutLocked } => (423, "This workout is over 24 hours old and is now read-only."),
            PlannerDataException { Error: PlannerDataError.InvalidWorkout } => (400, "Check the workout: choose valid exercises, one to five sets, reps from 0 to 100, non-negative weights and valid times."),
            PlannerDataException { Error: PlannerDataError.HolidayWorkdayConflict } => (400, "A holiday cannot also be a workday. Remove the manual holiday first, or change the bank-holiday setting."),
            PlannerDataException { Error: PlannerDataError.InvalidSchedule } => (400, "Check the schedule options and dates. Dates must be today or later and within the next 24 months."),
            PlannerDataException { Error: PlannerDataError.NotFound } => (404, "The requested routine, workout or item no longer exists. Reload the page."),
            PlannerDataException { Error: PlannerDataError.CycleDetected } => (409, "This would create a circular routine link, or copy a container inside itself. Choose another destination."),
            PlannerDataException { Error: PlannerDataError.StaleState } => (409, "This page has changed since you opened it. Reload to see the latest changes before editing again."),
            PlannerDataException { Error: PlannerDataError.Conflict } => (409, "This parent already contains that routine reference. Choose another routine or parent."),
            PlannerDataException { Error: PlannerDataError.InvalidOrder } => (409, "The items have changed. Reload before reordering."),
            PlannerDataException { Error: PlannerDataError.InvalidRequest or PlannerDataError.InvalidParent or PlannerDataError.ConstraintViolation } => (400, "The item or values are not valid for this routine. Check the item type and destination."),
            PlannerDataException { Error: PlannerDataError.Busy or PlannerDataError.Timeout } => (503, "The database is busy. Reload to check the latest state before trying again."),
            _ => (500, "The request could not be completed. Reload to check the latest state.")
        };
        logger.Log(status >= 500 ? LogLevel.Error : LogLevel.Warning, exception, "Planner request failed with {Status}", status);
        context.Response.StatusCode = status;
        await context.Response.WriteAsJsonAsync(new ProblemDetails { Status = status, Title = "Unable to complete the request", Detail = message }, cancellationToken);
        return true;
    }
}
