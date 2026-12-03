// The single API host serializes captures with its mutations, including background captures.
// Persisted past days never rebuild from current definitions. Server-offline gaps are labelled unavailable.
using System.Collections.Concurrent;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.EntityFrameworkCore;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Repositories;
using Planner.Identity;
namespace Planner.Api.Infrastructure;

/// <summary>Scoped trusted-worker ownership; HTTP input never sets this value.</summary>
public sealed class PlanWorkerOwner { public Guid? Id {get;set;} }
/// <summary>Owner selected by the server's trusted account enumeration.</summary>
public sealed record CapturedOwner(Guid Id):IPlannerOwner;
/// <summary>Serializes source mutations and captures within the deployed single API process.</summary>
public sealed class PlanHistoryCoordinator(DayPlanService days,PlanRepository plans,IPlannerOwner owner,TimeProvider clock)
{
    private static readonly ConcurrentDictionary<Guid,SemaphoreSlim> Gates=new();
    /// <summary>Acquires this account's capture/mutation gate; callers always dispose its lease.</summary>
    public async Task<IDisposable> EnterAsync(CancellationToken token)
    { var gate=Gates.GetOrAdd(owner.Id,_=>new(1,1));await gate.WaitAsync(token);return new Lease(gate); }
    /// <summary>Stores only today's current projection; SQL rejects crossing the London cutoff during capture.</summary>
    public async Task CaptureAsync(CancellationToken token)
    {
        var day=days.Today;var view=await days.BuildAsync(day,token);
        await plans.FeatureAsync("Capture",new {date=day,content=view with {CapturedAtUtc=clock.GetUtcNow().UtcDateTime,Overdue=[]}},token);
    }
    private sealed class Lease(SemaphoreSlim gate):IDisposable {public void Dispose()=>gate.Release();}
}
/// <summary>Captures source context before and after authenticated mutations without replaying writes.</summary>
public sealed class CapturePlanHistoryFilter(PlanHistoryCoordinator history,ILogger<CapturePlanHistoryFilter> logger):IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context,ActionExecutionDelegate next)
    {
        var request=context.HttpContext.Request;
        if(context.HttpContext.User.Identity?.IsAuthenticated!=true ||
           HttpMethods.IsGet(request.Method)||HttpMethods.IsHead(request.Method)||
           !(request.Path.StartsWithSegments("/api/routines")||request.Path.StartsWithSegments("/api/schedule")||
             request.Path.StartsWithSegments("/api/entries")||request.Path.StartsWithSegments("/api/plans"))) {await next();return;}
        using var lease=await history.EnterAsync(context.HttpContext.RequestAborted);
        await history.CaptureAsync(context.HttpContext.RequestAborted);
        var result=await next();
        if(result.Exception is null || result.ExceptionHandled)
        {
            try {await history.CaptureAsync(context.HttpContext.RequestAborted);}
            catch(Exception error) {logger.LogError(error,"Mutation acknowledged but daily capture needs retry");context.HttpContext.Response.Headers["X-Planner-History-Status"]="pending";}
        }
    }
}
/// <summary>Captures account days without requiring a browser; gaps during server downtime remain explicitly unknown.</summary>
public sealed class PlanHistoryWorker(IServiceScopeFactory scopes,ILogger<PlanHistoryWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        using var timer=new PeriodicTimer(TimeSpan.FromMinutes(1));
        do {
            try {
                using var ownersScope=scopes.CreateScope();
                var owners=await ownersScope.ServiceProvider.GetRequiredService<PlannerIdentityDbContext>().Users
                    .Where(u=>u.IsEnabled).Select(u=>u.Id).ToArrayAsync(token);
                foreach(var owner in owners){
                    using var scope=scopes.CreateScope();scope.ServiceProvider.GetRequiredService<PlanWorkerOwner>().Id=owner;
                    var history=scope.ServiceProvider.GetRequiredService<PlanHistoryCoordinator>();
                    using var lease=await history.EnterAsync(token);
                    await history.CaptureAsync(token);
                }
            }catch(OperationCanceledException)when(token.IsCancellationRequested){return;}
            catch(Exception error){logger.LogError(error,"Daily history capture needs retry; verify the planning upgrade");}
        }while(await timer.WaitForNextTickAsync(token));
    }
}
