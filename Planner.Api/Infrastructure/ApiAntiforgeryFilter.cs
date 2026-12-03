// Planner.Api/Infrastructure/ApiAntiforgeryFilter.cs
// Validates antiforgery tokens on API writes authenticated by the shared browser cookie.

using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace Planner.Api.Infrastructure;

/// <summary>
/// Validates antiforgery tokens on API writes authenticated by the shared browser cookie.
/// </summary>
public sealed class ApiAntiforgeryFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    /// <summary>
    /// Allows read-only verbs and validates the shared cookie/token pair before executing API
    /// mutations.
    /// </summary>
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        if (HttpMethods.IsGet(context.HttpContext.Request.Method) || HttpMethods.IsHead(context.HttpContext.Request.Method)
            || HttpMethods.IsOptions(context.HttpContext.Request.Method)) return;
        try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
        catch (AntiforgeryValidationException)
        {
            context.Result = new BadRequestObjectResult(new ProblemDetails { Status = 400, Detail = "Reload the page before saving changes." });
        }
    }
}
