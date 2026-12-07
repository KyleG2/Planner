// Planner.Api/Infrastructure/RefreshHabitResultsFilter.cs
// Refreshes dependent habit results after successful source writes without misreporting an already
// committed write as failed.

using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Planner.Business.Services;

namespace Planner.Api.Infrastructure;

// Refresh after every successful source mutation, even when the tracker is closed.
/// <summary>
/// Refreshes dependent habit results after successful source writes without misreporting an already
/// committed write as failed.
/// </summary>
public sealed class RefreshHabitResultsFilter(HabitService habits, ILogger<RefreshHabitResultsFilter> logger) : IAsyncActionFilter
{
    /// <summary>
    /// Refreshes habits after successful non-habit POST actions and marks a pending refresh if the
    /// source save already committed.
    /// </summary>
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var result = await next();
        if (result.Exception is not null || !HttpMethods.IsPost(context.HttpContext.Request.Method) ||
            context.Controller is Controllers.HabitsController or Controllers.DemoController or Controllers.AccountController ||
            (result.Result as ObjectResult)?.StatusCode >= 400) return;
        try { await habits.RefreshAsync(context.HttpContext.RequestAborted); }
        catch (Exception exception)
        {
            // The original change has already committed. Do not misreport it as
            // unsaved; opening a tracker also refreshes its still-editable dates.
            logger.LogError(exception, "Source saved, but habit refresh needs retry on the next request");
            context.HttpContext.Response.Headers["X-Planner-Habits-Pending"] = "true";
        }
    }
}
