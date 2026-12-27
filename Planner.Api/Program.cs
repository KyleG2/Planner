// Planner.Api/Program.cs
// API startup and dependency composition. Routes requests through business services to owner-scoped
// SQL repositories, with shared Identity, error handling and habit refresh.

using Planner.Identity;
using Planner.Identity.Demos;
using Microsoft.AspNetCore.Mvc;
using Planner.Business.Abstractions;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Infrastructure.Connections;
using Planner.DataAccess.Repositories;
using Planner.DataAccess.EntityFramework;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.AddPrivateConfiguration();

builder.Services.AddControllers(options => { options.Filters.Add<Planner.Api.Infrastructure.ApiAntiforgeryFilter>(); options.Filters.Add<Planner.Api.Infrastructure.CapturePlanHistoryFilter>(); options.Filters.Add<Planner.Api.Infrastructure.RefreshHabitResultsFilter>(); });
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<Planner.Api.Infrastructure.PlannerExceptionHandler>();

builder.Services.AddPlannerIdentity(builder.Configuration, builder.Environment, api: true);

var connectionString = builder.Configuration.GetConnectionString("PlannerDb")
    ?? throw new InvalidOperationException(
        "The PlannerDb connection string is not configured.");

// Resolve ownership per request and stamp it onto each planning connection before repositories
// access row-level-secured data.
builder.Services.AddScoped<Planner.Api.Infrastructure.PlanWorkerOwner>();
builder.Services.AddScoped<IPlannerOwner>(services=>services.GetRequiredService<Planner.Api.Infrastructure.PlanWorkerOwner>().Id is Guid owner
    ? new Planner.Api.Infrastructure.CapturedOwner(owner)
    : new Planner.Api.Infrastructure.AuthenticatedOwner(services.GetRequiredService<IHttpContextAccessor>()));
builder.Services.AddScoped<IPlannerConnectionFactory>(services => new PlannerConnectionFactory(connectionString, services.GetRequiredService<IPlannerOwner>()));
// A reversible, explicit cutover: enable only after the SQL upgrade and restricted-role
// acceptance checks. Both implementations share the SQL graph lock and rowversion contract.
var usePlanningEf=builder.Configuration.GetValue<bool>("PlanningPersistence:UseEfCore");
builder.Services.AddScoped<PlanningOwnerInterceptor>();
builder.Services.AddDbContext<PlanningDbContext>((services,options)=>options.UseSqlServer(connectionString)
    .AddInterceptors(services.GetRequiredService<PlanningOwnerInterceptor>()));
builder.Services.AddScoped<RoutineRepository>();
builder.Services.AddScoped<EfRoutineRepository>();
builder.Services.AddScoped<IRoutineRepository>(services=>usePlanningEf
    ?services.GetRequiredService<EfRoutineRepository>():services.GetRequiredService<RoutineRepository>());
builder.Services.AddScoped<IRoutineEditorRepository, RoutineEditorRepository>();
builder.Services.AddScoped<IRoutineService, RoutineService>();
// Use a shared injectable clock so business rules can be exercised with fixed time in the console
// harnesses.
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<Planner.Api.Infrastructure.ReminderStore>();
builder.Services.AddScoped<Planner.Api.Infrastructure.ReminderProjection>();
builder.Services.AddHttpClient<Planner.Api.Infrastructure.ReminderSender>(http => http.Timeout = TimeSpan.FromSeconds(10))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect=false })
    .RemoveAllLoggers();
builder.Services.AddHostedService<Planner.Api.Infrastructure.ReminderWorker>();
builder.Services.AddScoped<IScheduleRepository, ScheduleRepository>();
builder.Services.AddScoped<ScheduleService>();
builder.Services.AddScoped<IWorkoutRepository, WorkoutRepository>();
builder.Services.AddScoped<WorkoutService>();
builder.Services.AddScoped<CardioRepository>();
builder.Services.AddScoped<CardioService>();
builder.Services.AddScoped<HabitRepository>();
builder.Services.AddScoped<HabitService>();
builder.Services.AddScoped<EditorDraftRepository>();
builder.Services.AddScoped<EfEditorDraftRepository>();
builder.Services.AddScoped<IEditorDraftRepository>(services=>usePlanningEf
    ?services.GetRequiredService<EfEditorDraftRepository>():services.GetRequiredService<EditorDraftRepository>());
builder.Services.AddScoped<StructuralDraftService>();
// Demo owners are temporary sessions, not Identity accounts. Request filters still refresh their
// habits/history; account-enumerating workers belong only to the personal deployment.
if (!builder.Configuration.GetValue<bool>("PlannerDemo:Enabled"))
    builder.Services.AddHostedService<Planner.Api.Infrastructure.HabitRefreshWorker>();
builder.Services.AddHostedService<Planner.Api.Infrastructure.DemoCleanupWorker>();
builder.Services.AddScoped<IPlannerEntryRepository, PlannerEntryRepository>();
builder.Services.AddScoped<PlannerEntryService>();
builder.Services.AddScoped<PlanRepository>();
builder.Services.AddScoped<IPlanRepository>(services=>services.GetRequiredService<PlanRepository>());
builder.Services.AddScoped<PlanTreeService>();
builder.Services.AddScoped<DayPlanService>();
builder.Services.AddScoped<PlanFeatureService>();
builder.Services.AddScoped<Planner.Api.Infrastructure.PlanHistoryCoordinator>();
builder.Services.AddSingleton<Planner.Api.Infrastructure.PlanSchemaReadiness>();
if (!builder.Configuration.GetValue<bool>("PlannerDemo:Enabled"))
    builder.Services.AddHostedService<Planner.Api.Infrastructure.PlanHistoryWorker>();
// The holiday downloader is a singleton coordinator with scoped repository access; its gate prevents
// concurrent refreshes across requests.
builder.Services.AddHttpClient("BankHolidays", client => client.Timeout = TimeSpan.FromSeconds(8));
builder.Services.AddSingleton<Planner.Api.Infrastructure.BankHolidayRefresh>();

builder.Services.AddRateLimiter(options=>{
    options.RejectionStatusCode=429;
    options.AddPolicy("demo-start",context=>System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString()??"unknown",
        _=>new System.Threading.RateLimiting.FixedWindowRateLimiterOptions {PermitLimit=10,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
    options.AddPolicy("login",context=>System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString()??"unknown",
        _=>new System.Threading.RateLimiting.FixedWindowRateLimiterOptions {PermitLimit=15,Window=TimeSpan.FromMinutes(1),QueueLimit=0}));
});
var app = builder.Build();

app.UseExceptionHandler();
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseDemoAvailability();
app.UseAuthorization();
app.Use(async (context, next) => { context.Response.Headers.CacheControl = "no-store"; await next(); });

app.Use(async(context,next)=>{
    if(context.Request.Path.StartsWithSegments("/api")&&!context.Request.Path.StartsWithSegments("/api/account")&&!context.Request.Path.StartsWithSegments("/api/demo")&&context.User.Identity?.IsAuthenticated==true)
    {
        var readiness=context.RequestServices.GetRequiredService<Planner.Api.Infrastructure.PlanSchemaReadiness>();
        if(!await readiness.CheckAsync(context.RequestServices.GetRequiredService<IPlannerConnectionFactory>(),context.RequestAborted))
        {
            context.Response.StatusCode=503;
            await context.Response.WriteAsJsonAsync(new {detail="The planner database needs an update. Ask the administrator to apply the planning upgrade before continuing."});
            return;
        }
    }
    await next();
});
app.MapControllers();
app.MapGet("/health/live", () => Results.Text("Healthy")).AllowAnonymous();

app.Run();
