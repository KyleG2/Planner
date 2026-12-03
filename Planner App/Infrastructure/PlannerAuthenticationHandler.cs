// Planner App/Infrastructure/PlannerAuthenticationHandler.cs
// Forwards only the current request's account and antiforgery credentials to the API; pooled
// handlers retain no user state.

using Microsoft.AspNetCore.Antiforgery;

namespace Planner_App.Infrastructure;

// HttpClient handlers are pooled. Never store a user's cookies or tokens in a field.
/// <summary>
/// Forwards only the current request's account and antiforgery credentials to the API; pooled
/// handlers retain no user state.
/// </summary>
public sealed class PlannerAuthenticationHandler(IHttpContextAccessor accessor, IAntiforgery antiforgery,
    IWebHostEnvironment environment, ILogger<PlannerAuthenticationHandler> logger) : DelegatingHandler
{
    /// <summary>
    /// Copies current request credentials into one API request and rejects redirects that could
    /// forward them to an unintended destination.
    /// </summary>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var context = accessor.HttpContext ?? throw new InvalidOperationException("An authenticated request is required.");
        request.Headers.Remove("Cookie");
        var cookies = new List<string>();
        foreach (var name in new[] { "Planner.Account", "Planner.Antiforgery" })
        {
            // Include Identity's chunked cookies, if a ticket ever exceeds one cookie.
            foreach (var cookie in context.Request.Cookies.Where(c => c.Key == name || c.Key.StartsWith(name + "C", StringComparison.Ordinal)))
                cookies.Add(cookie.Key + "=" + cookie.Value);
        }
        request.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", cookies));
        if (request.Method != HttpMethod.Get && request.Method != HttpMethod.Head)
            request.Headers.TryAddWithoutValidation("RequestVerificationToken", antiforgery.GetTokens(context).RequestToken);
        var response = await base.SendAsync(request, cancellationToken);
        if ((int)response.StatusCode is >= 300 and < 400)
        {
            // API redirects usually mean the development HTTP/HTTPS profiles differ.
            // Do not follow them with the current user's authentication cookies.
            logger.LogError("Planner API returned {Status} from {Address}, redirecting to {Location}. Configure PlannerApi:BaseUrl to use the API's listening address directly.",
                (int)response.StatusCode, request.RequestUri?.GetLeftPart(UriPartial.Authority),
                response.Headers.Location is { IsAbsoluteUri: true } location ? location.GetLeftPart(UriPartial.Authority) : "a relative address");
            response.Dispose();
            throw new HttpRequestException(environment.IsDevelopment()
                ? "The website and API connection settings do not match. Start both using the same HTTP or HTTPS launch profile, then restart the website. Check PlannerApi:BaseUrl if you use custom ports."
                : "The planner service connection needs attention. Please contact the administrator.", null, System.Net.HttpStatusCode.BadGateway);
        }
        return response;
    }
}
