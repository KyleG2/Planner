// Render real demo Razor pages for isolated browser tests. No account, SQL or external API call is
// made. verify.cjs intercepts navigation and lifecycle requests against these synthetic pages.
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Controllers;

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
var authenticated=false;
await using var app=builder.Build();
app.Use(async(context,next)=>{
    if(authenticated){context.User=DemoTicket.Create(session);context.Items[DemoTicket.ContextKey]=session;}
    await next();
});
app.UseRouting();app.UseAuthorization();app.UseEndpoints(routes=>routes.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}"));
var pipeline=((IApplicationBuilder)app).Build();
foreach(var (route,name,active) in new[]{("/Demo","intro",false),("/Demo?expired=true","expired",false),("/Demo?ended=true","ended",false),
    ("/Demo?retry=true","retry",false),("/Demo","resume",true),("/Demo/Restart","restart",true),("/Home/Index","active",true),("/Account/Login","login",false),("/Home/Index?warning=idle","idle-warning",true),("/Home/Index?warning=absolute","absolute-warning",true)})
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
Console.WriteLine("Rendered demo/login/session pages, including first-render expiry warnings.");
sealed class NoRequests:HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)=>throw new InvalidOperationException("Demo fixture rendering must not send backend requests.");
}
