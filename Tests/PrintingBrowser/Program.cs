// Renders the actual MVC print views against controlled, authenticated, read-only API responses.
// No ports, SQL data or real login credentials are used. Pass the output fixture directory.
using System.Net;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Clients.Entries;
using Planner_App.Controllers;

#pragma warning disable ASP0014 // Building the middleware pipeline directly is intentional in this offline fixture renderer.

var destination=Path.GetFullPath(args[0]);Directory.CreateDirectory(destination);
var builder=WebApplication.CreateBuilder();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();builder.Services.AddAuthorization();
builder.Services.AddControllersWithViews().AddApplicationPart(typeof(PrintController).Assembly);
var client=new HttpClient(new PrintResponses()){BaseAddress=new Uri("https://print.fixture/")};
builder.Services.AddSingleton(new PlannerJsonClient(client));builder.Services.AddSingleton(new PlannerEntryApiClient(client));
builder.Services.AddSingleton(new DemoOptions { Enabled=true });
var demoSession=new DemoSession(Guid.NewGuid(),Guid.NewGuid(),DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddHours(2),30,"fixture");
var demoFixture=false;
var app=builder.Build();
app.Use(async(c,next)=>{if(demoFixture){c.User=DemoTicket.Create(demoSession);c.Items[DemoTicket.ContextKey]=demoSession;}else c.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"print-test-user")],"Fixture"));await next();});
app.UseRouting();app.UseAuthorization();app.UseEndpoints(r=>r.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}"));
var pipeline=((IApplicationBuilder)app).Build();
foreach(var (route,name) in new[]{("/Print/Day?date=2026-11-24","day"),("/Print/Todo/1?date=2026-11-24","todo"),("/Print/Batch?kind=todo&pick=1%7C2026-11-24%7Cfalse","batch-todo"),("/Print/Batch?kind=day&date=2026-11-23","batch-day"),("/Print/Prepare?kind=day&date=2026-11-23","week"),("/Print/Prepare?kind=todo&pick=1%7C2026-11-24%7Cfalse&pick=2%7C%7Ctrue","lists"),("/Print/Day?date=2026-11-24","demo-day")}){
 demoFixture=name.StartsWith("demo-",StringComparison.Ordinal);
 await using var scope=app.Services.CreateAsyncScope();using var body=new MemoryStream();
 var context=new DefaultHttpContext{RequestServices=scope.ServiceProvider};
 context.Request.Method="GET";context.Request.Scheme="https";context.Request.Host=new HostString("print.fixture");
 context.Request.Path=route.Split('?')[0];context.Request.QueryString=new QueryString("?"+route.Split('?',2)[1]);context.Response.Body=body;
 await pipeline(context);
 if(context.Response.StatusCode!=200)throw new Exception(route+" failed: "+context.Response.StatusCode);
 await File.WriteAllBytesAsync(Path.Combine(destination,name+".html"),body.ToArray());
 Console.WriteLine("Rendered "+name+"; cache="+context.Response.Headers.CacheControl);
}
sealed class PrintResponses:HttpMessageHandler{
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  if(request.Method!=HttpMethod.Get)throw new Exception("Printing attempted a mutation");
  var query=Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(request.RequestUri!.Query);
  var date=query["date"].ToString();
  var json=request.RequestUri.AbsolutePath=="/api/plans/day"
   ? System.Text.Json.JsonSerializer.Serialize(new{date,historyStatus="Live",items=Array.Empty<object>()})
   : System.Text.Json.JsonSerializer.Serialize(new{entry=new{id=int.Parse(request.RequestUri.Segments.Last()),type="R",title="Fixture list"},occurrenceDate=date.Length>0?date:null,isTemplate=query["template"]=="true",isArchived=false,items=Array.Empty<object>()});
  return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(json,Encoding.UTF8,"application/json")});
 }
}
