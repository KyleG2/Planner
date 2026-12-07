// Render real demo Razor pages for isolated browser tests. No account, SQL or external API call is
// made. verify.cjs intercepts navigation and lifecycle requests against these synthetic pages.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Security.Claims;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Controllers;
using Planner_App.Infrastructure;

#pragma warning disable ASP0014
var directory=Path.GetFullPath(args[0]);Directory.CreateDirectory(directory);
var builder=WebApplication.CreateBuilder();builder.Logging.ClearProviders();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();builder.Services.AddAuthorization();
builder.Services.AddControllersWithViews().AddApplicationPart(typeof(DemoController).Assembly);
var demoOptions=new DemoOptions{Enabled=true,SourceUrl="https://github.com/example/planner",EntryUrl="https://demo.kylesplanner.co.uk/Demo",SignInUrl="https://kylesplanner.co.uk/Account/Login"};
builder.Services.AddSingleton(demoOptions);
var client=new HttpClient(new NoRequests()){BaseAddress=new Uri("https://demo.fixture/")};
builder.Services.AddSingleton(new AccountApiClient(client,new HttpContextAccessor()));builder.Services.AddSingleton(new PlannerJsonClient(client));
var session=new DemoSession(Guid.NewGuid(),Guid.Parse("11111111-1111-4111-8111-111111111111"),DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddHours(2),30,"fixture");
var controller = new DemoController(new AccountApiClient(client,new HttpContextAccessor()),new PlannerJsonClient(client),demoOptions,new EphemeralDataProtectionProvider());
controller.ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() };
if (controller.Guide() is not RedirectToActionResult) throw new Exception("Anonymous guide access must return to the demo entry.");
controller.HttpContext.User = DemoTicket.Create(session);
if (controller.Guide() is not ViewResult) throw new Exception("An active demo can open the guide.");
if (controller.Index("routines") is not ViewResult) throw new Exception("An unvalidated demo claim must not be treated as an active session.");
var guided = await controller.Start(new DemoController.DemoInput { Destination = "guide" });
var untrusted = await controller.Start(new DemoController.DemoInput { Destination = "//example.com" });
if (guided is not LocalRedirectResult { Url: "/Demo/Guide" } || untrusted is not LocalRedirectResult { Url: "/Plans/Day" })
    throw new Exception("Demo entry must only redirect to an approved local destination.");
var destinations = new Dictionary<string,string> { ["day"]="/Plans/Day", ["schedule"]="/Schedule", ["routines"]="/Routines/Search", ["todos"]="/Todos/Search", ["habits"]="/Habits/Log", ["workouts"]="/Workouts/Log?kind=strength", ["print"]="/Print/Day", ["guide"]="/Demo/Guide" };
foreach (var (key,path) in destinations)
    if (await controller.Start(new DemoController.DemoInput { Destination=key }) is not LocalRedirectResult result || result.Url!=path)
        throw new Exception("An active demo must resume at the requested supported feature: "+key);
foreach (var invalid in new[]{"//evil.example", "https://evil.example", "/Account/Logout", "%2f%2fevil.example", "routines?x=1", "ROUTINES"})
    if (DemoDestinations.TryFind(invalid,out _) || DemoDestinations.Resolve(invalid).Path!="/Plans/Day") throw new Exception("Untrusted destination must fall back to Day Plan.");
var backend=new DemoBackend();
var backendClient=new HttpClient(backend){BaseAddress=new Uri("https://demo.fixture/")};
DemoController NewController() => new(new AccountApiClient(backendClient,new HttpContextAccessor()),new PlannerJsonClient(backendClient),demoOptions,new EphemeralDataProtectionProvider()) { ControllerContext=new ControllerContext { HttpContext=new DefaultHttpContext() } };
var anonymous=NewController();
if (await anonymous.Start(new DemoController.DemoInput { Destination="routines",CreationToken=Guid.NewGuid() }) is not LocalRedirectResult { Url:"/Routines/Search" } || backend.Calls!=1)
    throw new Exception("An anonymous feature request must provision a demo before redirecting.");
if (await NewController().Start(new DemoController.DemoInput { Destination="//evil.example",CreationToken=Guid.NewGuid() }) is not LocalRedirectResult { Url:"/Plans/Day" })
    throw new Exception("An anonymous start must not redirect to an arbitrary destination.");
backend.Status=HttpStatusCode.TooManyRequests;
var limited=await NewController().Start(new DemoController.DemoInput { Destination="workouts",CreationToken=Guid.NewGuid() });
if (limited is not ViewResult { ViewName:"Index", Model:DemoController.DemoInput { Destination:"workouts" } }) throw new Exception("A failed start must preserve the feature for retry.");
backend.Status=HttpStatusCode.Conflict;
var expired=await NewController().Start(new DemoController.DemoInput { Destination="habits",CreationToken=Guid.NewGuid() });
if (expired is not RedirectToActionResult redirect || redirect.RouteValues?["to"]?.ToString()!="habits" || redirect.RouteValues?["expired"]?.ToString()!="true") throw new Exception("An expired intent must retain the selected feature.");
var ordinary=NewController();ordinary.HttpContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"normal")],"Fixture"));
var calls=backend.Calls;
if (await ordinary.Start(new DemoController.DemoInput { Destination="routines",CreationToken=Guid.NewGuid() }) is not ConflictObjectResult || backend.Calls!=calls) throw new Exception("A normal account must not be replaced by a demo start.");
var authenticated=false;
await using var app=builder.Build();
app.Use(async(context,next)=>{
    if(authenticated){context.User=DemoTicket.Create(session);context.Items[DemoTicket.ContextKey]=session;}
    await next();
});
app.UseRouting();app.UseAuthorization();app.UseEndpoints(routes=>routes.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}"));
var pipeline=((IApplicationBuilder)app).Build();
foreach(var (route,name,active) in new[]{("/Demo","intro",false),("/Demo?expired=true","expired",false),("/Demo?ended=true","ended",false),
    ("/Demo?retry=true","retry",false),("/Demo?to=routines","routines-entry",false),("/Demo?to=workouts","workouts-entry",false),("/Demo?to=https%3A%2F%2Fevil.example","invalid-entry",false),("/Demo","resume",true),("/Demo/Guide","guide",true),("/Demo/Restart","restart",true),("/Home/Index","active",true),("/Account/Login","login",false),("/Home/Index?warning=idle","idle-warning",true),("/Home/Index?warning=absolute","absolute-warning",true)})
{
    demoOptions.Enabled=route!="/Account/Login";
    var now=DateTimeOffset.UtcNow;
    session=new DemoSession(session.Id,session.OwnerId,now.AddMinutes(-5),route.Contains("warning=idle")?now.AddMinutes(-28):now,route.Contains("warning=absolute")?now.AddMinutes(2):now.AddHours(2),30,"fixture");
    authenticated=active;await using var scope=app.Services.CreateAsyncScope();using var body=new MemoryStream();
    var context=new DefaultHttpContext{RequestServices=scope.ServiceProvider};context.Request.Method="GET";context.Request.Scheme="https";context.Request.Host=new("demo.fixture");
    var parts=route.Split('?',2);context.Request.Path=parts[0];context.Request.QueryString=parts.Length==2?new QueryString("?"+parts[1]):QueryString.Empty;context.Response.Body=body;
    await pipeline(context);if(context.Response.StatusCode!=200)throw new Exception("Could not render "+name+": "+context.Response.StatusCode);
    await File.WriteAllBytesAsync(Path.Combine(directory,name+".html"),body.ToArray());
}
authenticated=true;
foreach (var (key,path) in destinations)
{
    await using var scope=app.Services.CreateAsyncScope();using var body=new MemoryStream();
    var context=new DefaultHttpContext{RequestServices=scope.ServiceProvider};context.Request.Method="GET";context.Request.Scheme="https";context.Request.Host=new("demo.fixture");
    context.Request.Path="/Demo";context.Request.QueryString=new QueryString("?to="+key);context.Response.Body=body;
    await pipeline(context);
    if(context.Response.StatusCode!=302 || context.Response.Headers.Location.ToString()!=path) throw new Exception("Existing demo must open its selected page without provisioning: "+key);
}
Console.WriteLine("Rendered demo/login/session pages, including first-render expiry warnings.");
sealed class DemoBackend:HttpMessageHandler
{
    public HttpStatusCode Status { get; set; }=HttpStatusCode.OK;
    public int Calls { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token) { Calls++;return Task.FromResult(new HttpResponseMessage(Status)); }
}
sealed class NoRequests:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>throw new InvalidOperationException("Demo fixture rendering must not send backend requests.");
}
