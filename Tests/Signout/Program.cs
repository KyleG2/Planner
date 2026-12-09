// Test the real website sign-out action using synthetic cookies and a stubbed API. This does not
// connect to a database, an external service, or any personal account.
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Controllers;

var builder = WebApplication.CreateBuilder(args);
builder.Logging.ClearProviders();
builder.WebHost.UseUrls("http://127.0.0.1:0");
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();
builder.Services.AddAuthentication(IdentityConstants.ApplicationScheme).AddCookie(IdentityConstants.ApplicationScheme, options => {
    options.Cookie.Name = "Planner.Account";
    // Identity's successful security-stamp validation requests this renewal on the website.
    options.Events.OnValidatePrincipal = context => { context.ShouldRenew = true; return Task.CompletedTask; };
});
builder.Services.AddAuthorization(options => options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
builder.Services.AddAntiforgery();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton(new DemoOptions());
var backend = new FakeApi();
builder.Services.AddSingleton(sp => new AccountApiClient(new HttpClient(backend) { BaseAddress = new Uri("https://api.fixture/") }, sp.GetRequiredService<IHttpContextAccessor>()));
builder.Services.AddControllersWithViews(options => options.Filters.Add(new AutoValidateAntiforgeryTokenAttribute())).AddApplicationPart(typeof(AccountController).Assembly);
await using var app = builder.Build();
app.UseRouting(); app.UseAuthentication(); app.UseAuthorization();
app.MapGet("/fixture-login", async context => {
    var principal = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "synthetic")], IdentityConstants.ApplicationScheme));
    await context.SignInAsync(IdentityConstants.ApplicationScheme, principal);
}).AllowAnonymous();
app.MapGet("/fixture-token", (HttpContext context, IAntiforgery antiforgery) => antiforgery.GetAndStoreTokens(context).RequestToken!);
app.MapGet("/fixture-protected", () => "authenticated");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");
await app.StartAsync();
var address = app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
using var client = new HttpClient(new HttpClientHandler { CookieContainer = new CookieContainer(), AllowAutoRedirect = false }) { BaseAddress = new Uri(address) };
static void Check(bool ok, string description) { if (!ok) throw new Exception(description); Console.WriteLine("PASS " + description); }
await client.GetAsync("/fixture-login");
Check((await client.GetAsync("/fixture-protected")).StatusCode == HttpStatusCode.OK, "synthetic account starts signed in");
var token = await client.GetStringAsync("/fixture-token");
var missingToken = await client.PostAsync("/Account/Logout", new FormUrlEncodedContent([]));
Check(missingToken.StatusCode == HttpStatusCode.BadRequest, $"sign-out requires an antiforgery token (status {(int)missingToken.StatusCode})");
FormUrlEncodedContent Form() => new([new KeyValuePair<string, string>("__RequestVerificationToken", token)]);
backend.Status = HttpStatusCode.Unauthorized;
Check((await client.PostAsync("/Account/Logout", Form())).StatusCode == HttpStatusCode.Unauthorized, "backend rejection is reported");
Check((await client.GetAsync("/fixture-protected")).StatusCode == HttpStatusCode.OK, "backend rejection preserves the existing session");
backend.Status = HttpStatusCode.OK;
var logout = await client.PostAsync("/Account/Logout", Form());
Check(logout.StatusCode == HttpStatusCode.Redirect && logout.Headers.Location?.ToString() == "/Account/Login", "successful sign-out redirects to login");
var cookies = logout.Headers.TryGetValues("Set-Cookie", out var values) ? values.ToArray() : [];
Check(cookies.Length > 0 && cookies.All(c => c.Contains("expires=", StringComparison.OrdinalIgnoreCase)), "website does not renew the account cookie after sign-out");
Check((await client.GetAsync("/fixture-protected")).StatusCode == HttpStatusCode.Redirect, "signed-out browser cannot access an authenticated page");
await app.StopAsync();

sealed class FakeApi : HttpMessageHandler
{
    public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.RequestUri?.AbsolutePath != "/api/account/logout") throw new Exception("Unexpected fixture request");
        var response = new HttpResponseMessage(Status);
        if (Status == HttpStatusCode.OK) response.Headers.TryAddWithoutValidation("Set-Cookie", "Planner.Account=; expires=Thu, 01 Jan 1970 00:00:00 GMT; path=/; samesite=lax; httponly");
        return Task.FromResult(response);
    }
}
