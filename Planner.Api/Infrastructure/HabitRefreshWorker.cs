// Planner.Api/Infrastructure/HabitRefreshWorker.cs
// Refreshes editable automatic habit results for enabled accounts even when no browser is open.

using Microsoft.EntityFrameworkCore;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Infrastructure.Connections;
using Planner.DataAccess.Repositories;
using Planner.Identity;

namespace Planner.Api.Infrastructure;

// Scheduled day boundaries also change applicability, even with no browser open.
// This trusted worker enumerates enabled accounts, then uses the same restricted
// owner connection and rules as ordinary requests. HTTP callers cannot supply it an owner.
/// <summary>
/// Refreshes editable automatic habit results for enabled accounts even when no browser is open.
/// </summary>
public sealed class HabitRefreshWorker(IServiceScopeFactory scopes, IConfiguration configuration,
    TimeProvider clock, ILogger<HabitRefreshWorker> logger) : BackgroundService
{
    /// <summary>
    /// Enumerates enabled accounts at startup and each minute and refreshes each account
    /// independently with an explicit trusted owner context.
    /// </summary>
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue("Habits:BackgroundRefreshEnabled", true)) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var identity = scope.ServiceProvider.GetRequiredService<PlannerIdentityDbContext>();
                var owners = await identity.Users.Where(u => u.IsEnabled).Select(u => u.Id).ToListAsync(stoppingToken);
                foreach (var owner in owners)
                {
                    try
                    {
                        var connection = new PlannerConnectionFactory(configuration.GetConnectionString("PlannerDb")!, new WorkerOwner(owner));
                        await new HabitService(new HabitRepository(connection), clock).RefreshAsync(stoppingToken);
                    }
                    catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
                    catch (Exception error) { logger.LogError(error, "Could not refresh habit results for account {OwnerId}", owner); }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error) { logger.LogError(error, "Habit refresh could not run; check that the account database upgrade is complete"); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
    /// <summary>
    /// Carries an enabled account ID selected by the trusted background worker into owner-scoped SQL
    /// connections.
    /// </summary>
    private sealed record WorkerOwner(Guid Id) : IPlannerOwner;
}
