// Runs only in a dedicated demo deployment. A bounded batch and short transactions let cleanup
// retry failures safely without holding the planning graph lock across a timer interval.
using Planner.Identity.Demos;

namespace Planner.Api.Infrastructure;

/// <summary>Removes expired visitor content while leaving revocation tombstones for delayed writes.</summary>
public sealed class DemoCleanupWorker(IServiceScopeFactory scopes, DemoOptions options, ILogger<DemoCleanupWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Enabled) return;
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var store = scope.ServiceProvider.GetRequiredService<IDemoSessionStore>();
                for (var i = 0; i < 10 && await store.CleanupOneAsync(stoppingToken); i++) { }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception error)
            { logger.LogWarning("Demo cleanup failed ({ErrorType}); the next cycle will retry. Expired access stays revoked.", error.GetType().Name); }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
