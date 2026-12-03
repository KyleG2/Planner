// Access stays closed during a validation outage, but an unavailable database must not be reported
// as expiry or render a signed-out layout that clears the visitor's browser recovery drafts.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Planner.Identity.Demos;

/// <summary>Distinguishes temporary session-store failures from confirmed expiry at both hosts.</summary>
public static class DemoAvailability
{
    /// <summary>Runs after authentication, before authorization or controller antiforgery validation.</summary>
    public static IApplicationBuilder UseDemoAvailability(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.Items[DemoTicket.UnavailableKey] is not true || context.Request.Path.StartsWithSegments("/health"))
        { await next(); return; }
        context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        context.Response.Headers.CacheControl = "no-store";
        context.Response.Headers.RetryAfter = "5";
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        var json = context.Request.Path.StartsWithSegments("/api") || !HttpMethods.IsGet(context.Request.Method)
            || context.Request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase)
            || context.Request.Headers["Sec-Fetch-Dest"] == "empty";
        if (json)
            await context.Response.WriteAsJsonAsync(new { detail = "The demo is temporarily unavailable. Keep this page open and try again shortly.", code = "demo-unavailable" });
        else
        {
            context.Response.ContentType = "text/html; charset=utf-8";
            context.Response.Headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
            await context.Response.WriteAsync("<!doctype html><html lang=\"en\"><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width,initial-scale=1\"><title>Planner temporarily unavailable</title><main><h1>Planner is temporarily unavailable</h1><p>Your demo has not been reset. Keep any open editor tabs and try again shortly.</p><p><a href=\"/Demo\">Try again</a></p></main></html>");
        }
    });
}
