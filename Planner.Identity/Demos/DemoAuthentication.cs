// Demo validation precedes Identity's security-stamp check because visitor identities are private,
// temporary principals with no reusable account. No validity result is cached between requests.
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Planner.Identity.Demos;

/// <summary>Shared fail-closed cookie validation and issuance for visitor sessions.</summary>
public static class DemoAuthentication
{
    /// <summary>Checks persistence on both hosts; background requests never count as activity.</summary>
    public static async Task ValidateAsync(CookieValidatePrincipalContext context, bool api)
    {
        context.ShouldRenew = false;
        var services = context.HttpContext.RequestServices;
        var options = services.GetRequiredService<DemoOptions>();
        if (options.Enabled && context.Principal is not null && DemoTicket.TryRead(context.Principal, out var session, out var owner))
        {
            try
            {
                var request = context.Request;
                var navigation = !api && HttpMethods.IsGet(request.Method)
                    && request.Headers["Sec-Fetch-Dest"] == "document" && request.Headers["Sec-Fetch-Mode"] == "navigate";
                var current = await services.GetRequiredService<IDemoSessionStore>().ReadAsync(session, owner, navigation, request.HttpContext.RequestAborted);
                if (current is not null) { context.HttpContext.Items[DemoTicket.ContextKey] = current; return; }
            }
            catch (Exception error) when (error is not OperationCanceledException)
            {
                context.HttpContext.Items[DemoTicket.UnavailableKey] = true;
                // Never include connection strings, ticket values or SQL statement text in logs.
                services.GetRequiredService<ILoggerFactory>().CreateLogger("DemoAuthentication")
                    .LogWarning("Demo validation failed ({ErrorType}); access was rejected.", error.GetType().Name);
            }
        }
        context.RejectPrincipal();
    }

    /// <summary>Issues a session cookie after seeding, bounded by the server's absolute deadline.</summary>
    public static Task SignInAsync(HttpContext context, DemoSession session) => context.SignInAsync(
        IdentityConstants.ApplicationScheme, DemoTicket.Create(session), new AuthenticationProperties
        { IsPersistent = false, AllowRefresh = false, IssuedUtc = session.StartedAtUtc, ExpiresUtc = session.ExpiresAtUtc });
}
