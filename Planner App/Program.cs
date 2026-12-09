// Planner App/Program.cs
// MVC website startup. Registers views, shared Identity and authenticated HTTP clients to
// Planner.Api; it does not host the planning business services.

using Planner.Identity;
using Planner.Identity.Demos;
using Planner_App.Infrastructure;
using Microsoft.AspNetCore.Mvc;
using System.Threading.RateLimiting;
using Planner_App.Clients.Routines;

// Compose the website host before starting its request pipeline.
var builder = WebApplication.CreateBuilder(args);
builder.AddPrivateConfiguration();
builder.Services.AddPlannerProxy(builder.Configuration);
var isDemo = builder.Configuration.GetValue<bool>("PlannerDemo:Enabled");
if (isDemo)
    builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = DemoTrafficLimits.MaximumRequestBodyBytes);

// Apply antiforgery validation to browser mutations and use shared account authentication.
builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute()));
builder.Services.AddPlannerIdentity(builder.Configuration, builder.Environment);
builder.Services.AddTransient<PlannerAuthenticationHandler>();
// Limit login attempts per remote IP in addition to Identity's per-account lockout.
builder.Services.AddRateLimiter(options => { options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    if (isDemo) options.GlobalLimiter = DemoTrafficLimits.Create();
    options.AddPolicy("login", context => RateLimitPartition.GetFixedWindowLimiter(
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
    { PermitLimit = 15, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })); });
builder.Services.AddRateLimiter(options => options.AddPolicy("demo-start", context => RateLimitPartition.GetFixedWindowLimiter(
    context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
    { PermitLimit = 5, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 })));

var plannerApiBaseUrl = builder.Configuration["PlannerApi:BaseUrl"]
    ?? throw new InvalidOperationException(
        "The Planner API base URL is not configured.");

if (!builder.Environment.IsDevelopment() && new Uri(plannerApiBaseUrl).Scheme != "https")
    throw new InvalidOperationException("Use an HTTPS PlannerApi:BaseUrl outside Development.");

// Typed clients share configuration but never a cookie jar. PlannerAuthenticationHandler supplies
// the current request credentials and rejects API redirects.
builder.Services.AddHttpClient<IRoutineApiClient, RoutineApiClient>(client =>
{
    client.BaseAddress = new Uri(plannerApiBaseUrl);
})
.ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
{
    UseCookies = false, AllowAutoRedirect = false
}).AddHttpMessageHandler<PlannerAuthenticationHandler>();

builder.Services.AddHttpClient<Planner_App.Clients.Schedule.ScheduleApiClient>(client =>
{
    client.BaseAddress = new Uri(plannerApiBaseUrl);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<PlannerAuthenticationHandler>();

builder.Services.AddHttpClient<Planner_App.Clients.Workouts.WorkoutApiClient>(client =>
{
    client.BaseAddress = new Uri(plannerApiBaseUrl);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<PlannerAuthenticationHandler>();
builder.Services.AddHttpClient<Planner_App.Clients.Entries.PlannerEntryApiClient>(client =>
{
    client.BaseAddress = new Uri(plannerApiBaseUrl);
}).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<PlannerAuthenticationHandler>();

builder.Services.AddHttpClient<Planner_App.Clients.PlannerJsonClient>(client => client.BaseAddress = new Uri(plannerApiBaseUrl))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false })
    .AddHttpMessageHandler<PlannerAuthenticationHandler>();

builder.Services.AddHttpClient<Planner_App.Clients.AccountApiClient>(client=>client.BaseAddress=new Uri(plannerApiBaseUrl))
    .ConfigurePrimaryHttpMessageHandler(()=>new HttpClientHandler {UseCookies=false,AllowAutoRedirect=false})
    .AddHttpMessageHandler<PlannerAuthenticationHandler>();
var app = builder.Build();
// Apply trusted proxy headers before HTTPS redirection so the website sees the original external
// scheme.
app.UseForwardedHeaders();

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseRouting();

app.UseRateLimiter();
app.UseAuthentication();
app.UseDemoAvailability();
app.UseAuthorization();
// Authenticated pages and JSON must not be cached; response headers also restrict framing, form
// targets and referrer leakage.
app.Use(async (context, next) =>
{
    context.Response.Headers.CacheControl = "no-store";
    context.Response.Headers["X-Content-Type-Options"] = "nosniff";
    context.Response.Headers["Referrer-Policy"] = "same-origin";
    context.Response.Headers["Content-Security-Policy"] = "frame-ancestors 'none'; base-uri 'self'; form-action 'self'";
    await next();
});

app.MapStaticAssets().AllowAnonymous();
app.MapGet("/health/live", () => Results.Text("Healthy")).AllowAnonymous();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}")
    .WithStaticAssets();


app.Run();
