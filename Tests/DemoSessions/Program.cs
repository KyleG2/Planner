// In-process HTTP acceptance using real MVC/API controllers, protected cookies and antiforgery.
// Only the persistent demo store is replaced with a clock-controlled fake. No SQL data is touched.
using System.Net;
using System.Security.Claims;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Planner.Identity;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Infrastructure;

var checks = 0;
void Check(bool ok, string name) { if (!ok) throw new Exception(name); checks++; }
// Authentication and demo lifecycle posts are not planner mutations. In particular, a start
// has no authenticated owner yet, while a restart/end may have just revoked its old owner.
async Task<bool> HabitRefreshPending(object target)
{
    var http=new DefaultHttpContext();http.Request.Method="POST";
    var action=new ActionContext(http,new RouteData(),new ActionDescriptor());
    var filters=new List<IFilterMetadata>();
    var executing=new ActionExecutingContext(action,filters,new Dictionary<string,object?>(),target);
    var filter=new Planner.Api.Infrastructure.RefreshHabitResultsFilter(null!,NullLogger<Planner.Api.Infrastructure.RefreshHabitResultsFilter>.Instance);
    await filter.OnActionExecutionAsync(executing,()=>Task.FromResult(new ActionExecutedContext(action,filters,target){Result=new OkObjectResult(new {saved=true})}));
    return http.Response.Headers.ContainsKey("X-Planner-Habits-Pending");
}
Check(!await HabitRefreshPending(new Planner.Api.Controllers.DemoController(null!,new DemoOptions(),NullLogger<Planner.Api.Controllers.DemoController>.Instance)),"demo lifecycle posts do not trigger habit refresh");
Check(!await HabitRefreshPending(new Planner.Api.Controllers.AccountController(null!,null!,new DemoOptions())),"account posts do not trigger habit refresh");
Check(await HabitRefreshPending(new object()),"successful planning mutations still attempt habit refresh");
var clock = new TestClock(); var store = new TestStore(clock);
var protector = new EphemeralDataProtectionProvider();
WebApplicationBuilder Builder(string assembly)
{
    var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development", ApplicationName = assembly });
    builder.Logging.ClearProviders();
    builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> {
        ["ConnectionStrings:PlannerDb"] = "Server=unused;Database=Planner_DemoTest;Integrated Security=True;Encrypt=True;TrustServerCertificate=True",
        ["PlannerDemo:Enabled"] = "true", ["PlannerIdentity:KeyRingPath"] = Path.GetTempPath()
    });
    builder.WebHost.UseUrls("http://127.0.0.1:0");
    builder.Services.AddPlannerIdentity(builder.Configuration, builder.Environment, api: assembly == typeof(Planner.Api.Controllers.DemoController).Assembly.FullName);
    builder.Services.AddSingleton<IDataProtectionProvider>(protector);
    builder.Services.AddSingleton<IDemoSessionStore>(store);
    builder.Services.AddRateLimiter(o => {
        o.AddPolicy("demo-start", _ => System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("test"));
        o.AddPolicy("login", _ => System.Threading.RateLimiting.RateLimitPartition.GetNoLimiter("test"));
    });
    return builder;
}
var apiBuilder = Builder(typeof(Planner.Api.Controllers.DemoController).Assembly.FullName!);
apiBuilder.Services.AddControllers(o => o.Filters.Add<Planner.Api.Infrastructure.ApiAntiforgeryFilter>()).AddApplicationPart(typeof(Planner.Api.Controllers.DemoController).Assembly);
await using var api = apiBuilder.Build();
api.UseRouting(); api.UseRateLimiter(); api.UseAuthentication(); api.UseDemoAvailability(); api.UseAuthorization(); api.MapControllers(); await api.StartAsync();
var apiUrl = new Uri(api.Urls.Single());
var webBuilder = Builder(typeof(Planner_App.Controllers.DemoController).Assembly.FullName!);
webBuilder.Services.AddControllersWithViews(o => o.Filters.Add(new AutoValidateAntiforgeryTokenAttribute())).AddApplicationPart(typeof(Planner_App.Controllers.DemoController).Assembly);
webBuilder.Services.AddTransient<PlannerAuthenticationHandler>();
webBuilder.Services.AddHttpClient<AccountApiClient>(c => c.BaseAddress = apiUrl).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<PlannerAuthenticationHandler>();
webBuilder.Services.AddHttpClient<PlannerJsonClient>(c => c.BaseAddress = apiUrl).ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }).AddHttpMessageHandler<PlannerAuthenticationHandler>();
await using var web = webBuilder.Build();
web.UseRouting(); web.UseRateLimiter(); web.UseAuthentication(); web.UseDemoAvailability(); web.UseAuthorization(); web.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}"); await web.StartAsync();
var webUrl = new Uri(web.Urls.Single());
HttpClient Browser(CookieContainer jar) => new(new HttpClientHandler { CookieContainer = jar, AllowAutoRedirect = false }) { BaseAddress = webUrl };
async Task<string> Form(HttpClient browser, string route = "/Demo")
{
    var html = await browser.GetStringAsync(route);
    var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
    Check(match.Success, "rendered form includes antiforgery"); return WebUtility.HtmlDecode(match.Groups[1].Value);
}
async Task<HttpResponseMessage> Submit(HttpClient browser, string route, Guid intent)
{
    var csrf = await Form(browser, route == "/Demo/Restart" ? route : "/Demo");
    return await browser.PostAsync(route, new FormUrlEncodedContent(new Dictionary<string, string> { ["CreationToken"] = intent.ToString(), ["__RequestVerificationToken"] = csrf }));
}
async Task<HttpResponseMessage> Activity(HttpClient browser)
{
    var csrf = await Form(browser);
    using var request = new HttpRequestMessage(HttpMethod.Post, "/Demo/Activity"); request.Headers.Add("RequestVerificationToken", csrf);
    return await browser.SendAsync(request);
}
async Task<Guid> Intent(HttpClient browser,string route="/Demo")
{
    var html=await browser.GetStringAsync(route);
    var match=Regex.Match(html,"name=\"CreationToken\"[^>]*value=\"([^\"]+)\"");
    return Guid.Parse(WebUtility.HtmlDecode(match.Groups[1].Value));
}
try
{
    foreach(var zoneName in new[]{"Europe/London","America/New_York","Pacific/Auckland","Pacific/Kiritimati"})
    foreach(var instant in new[]{"2026-12-02T20:00:00Z","2027-01-01T00:15:00Z","2028-03-01T00:15:00Z","2027-03-29T00:15:00Z","2027-11-07T14:00:00Z"})
    {
        var now=DateTimeOffset.Parse(instant);var zone=TimeZoneInfo.FindSystemTimeZoneById(zoneName);
        var sample=DemoSamplePlanner.Create(now,zone);var current=DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now,zone).DateTime);
        Check(sample.Today==current&&sample.Version==DemoSamplePlanner.CurrentVersion,"sample uses the visitor planning date and version");
        Check(sample.Routines.Count==5&&sample.Entries.Select(e=>e.Type).Distinct().Count()==6,"sample covers reusable routines and every planner entry kind");
        Check(sample.Workouts.All(w=>w.StartedAtUtc<w.FinishedAtUtc&&w.FinishedAtUtc<now&&DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(w.StartedAtUtc,zone).DateTime)==w.LocalDate),"workout dates and UTC offsets agree across DST and year/month boundaries");
        Check(sample.Cardio.All(c=>c.StartedAtUtc.AddSeconds(c.DurationSeconds)<now&&DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(c.StartedAtUtc,zone).DateTime)==c.LocalDate),"cardio history is complete and in the past");
        Check(sample.HabitBooks.Any(b=>b.Month==new DateOnly(current.Year,current.Month,1))&&sample.HabitBooks.Count==2,"current and previous month trackers exist even on day one");
        Check(sample.HabitBooks.All(b=>b.Records.All(r=>r.Date.Year==b.Month.Year&&r.Date.Month==b.Month.Month&&r.Date<=current&&b.Definitions.Any(d=>d.Id==r.HabitId))),"all records belong to their month and definition");
        Check(sample.HabitBooks.All(b=>b.Definitions.All(d=>d.Dependencies.All(dep=>dep.HabitId is null||b.Definitions.Any(source=>source.Id==dep.HabitId)))),"automatic numeric conditions refer to their own month's source");
        Check(sample.HabitBooks.SelectMany(b=>b.Definitions).Select(d=>d.Id).Distinct().Count()==14,"month copies have independent habit identities");
        var secondSeed=DemoSamplePlanner.Create(now,zone);
        Check(!sample.HabitBooks.Select(b=>b.Id).Intersect(secondSeed.HabitBooks.Select(b=>b.Id)).Any(),"visitors never share generated habit identities");
        Check(System.Text.Encoding.Unicode.GetByteCount(sample.ToJson())<250000,"full sample stays within the bounded SQL import size");
        foreach(var book in sample.HabitBooks)
        {
            var worked=book.Definitions.Single(d=>d.Title=="Worked out").Id;
            var dates=sample.Workouts.Select(w=>w.LocalDate).Concat(sample.Cardio.Select(c=>c.LocalDate)).ToHashSet();
            Check(book.Records.Where(r=>r.HabitId==worked).All(r=>(r.Value=="Y")==dates.Contains(r.Date)),"historical automatic workout values agree with recorded activity");
        }
    }
    Check(!DemoOptions.Read(new ConfigurationBuilder().Build()).Enabled, "demo is disabled by default");
    var portal = DemoOptions.Read(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
        ["PlannerDemo:EntryUrl"]="https://demo.kylesplanner.co.uk/Demo",
        ["PlannerDemo:SignInUrl"]="https://kylesplanner.co.uk/Account/Login"
    }).Build());
    Check(!portal.Enabled && portal.EntryUrl=="https://demo.kylesplanner.co.uk/Demo", "a normal login can link to the demo without enabling demo authentication");
    foreach(var key in new[]{"EntryUrl","SignInUrl"})
        foreach(var value in new[]{"/Demo","http://demo.kylesplanner.co.uk/Demo","javascript:alert(1)","https://person:secret@demo.kylesplanner.co.uk/","https://demo.kylesplanner.co.uk/#fragment"})
        {
            try { DemoOptions.Read(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {{"PlannerDemo:"+key,value}}).Build()); throw new Exception("Unsafe portal link accepted"); }
            catch(InvalidOperationException) { checks++; }
        }
    foreach (var name in new[] { "PlannerDb", "Demo", "Planner_Demo_Backup", "Planner_DemoTest_backup" }) Check(!DemoOptions.IsDemoDatabase(name), "ordinary database rejected: " + name);
    Check(DemoOptions.IsDemoDatabase("Planner_Demo") && DemoOptions.IsDemoDatabase("Planner_DemoTest"), "dedicated names accepted");
    foreach (var setting in new[] { ("ConnectionStrings:PlannerDb", "Server=unused;Database=PlannerDb"), ("ConnectionStrings:PlannerIdentity", "Server=unused;Database=PlannerDb"), ("PlannerDemo:IdleMinutes", "121"), ("PlannerDemo:MaximumSessions", "0"), ("PlannerDemo:SourceUrl", "https://github.com.evil.example/repo") })
    {
        var config = new ConfigurationBuilder().AddInMemoryCollection(webBuilder.Configuration.AsEnumerable()).AddInMemoryCollection(new Dictionary<string, string?> { [setting.Item1] = setting.Item2 }).Build();
        try { DemoOptions.Read(config); throw new Exception("Invalid configuration accepted"); } catch (InvalidOperationException) { checks++; }
    }
    var jarA = new CookieContainer(); using var a = Browser(jarA);
    using var firstVisit=await a.GetAsync("/Home/Index");
    Check(firstVisit.StatusCode==HttpStatusCode.Redirect&&firstVisit.Headers.Location?.ToString()=="/Demo","first-time entry does not show a false session-expired message");
    using var loginPage=await a.GetAsync("/Account/Login");
    Check(loginPage.StatusCode==HttpStatusCode.Redirect&&loginPage.Headers.Location?.ToString()=="/Demo", "public demo entry leads directly to the demo form");
    Check((await a.PostAsync("/Demo/Start", new FormUrlEncodedContent(new Dictionary<string, string>()))).StatusCode == HttpStatusCode.BadRequest, "anonymous start rejects missing antiforgery");
    var invalidToken=await Form(a);
    Check((await a.PostAsync("/Demo/Start",new FormUrlEncodedContent(new Dictionary<string,string>{{"CreationToken","invalid"},{"__RequestVerificationToken",invalidToken}}))).StatusCode==HttpStatusCode.BadRequest&&store.Starts==0,"malformed start intent does not provision a planner");
    var intent = await Intent(a);
    using var start = await Submit(a, "/Demo/Start", intent);
    Check(start.StatusCode == HttpStatusCode.Redirect && start.Headers.Location?.ToString() == "/Plans/Day", "start passes through real MVC and API and redirects");
    Check(store.Starts == 1 && jarA.GetCookies(webUrl)["Planner.Account"] is not null, "one seeded identity and a protected cookie");
    var first = store.Find(intent); var firstCookie = jarA.GetCookieHeader(webUrl);
    var htmlA = await a.GetStringAsync("/Demo");
    Check(htmlA.Contains("data-planner-owner=\"" + first.OwnerId) && htmlA.Contains("End demo") && htmlA.Contains("Restart demo"), "layout exposes correct owner and demo actions");
    Check(!jarA.GetCookies(webUrl)["Planner.Account"]!.Expires.Equals(DateTime.MaxValue) && jarA.GetCookies(webUrl)["Planner.Account"]!.Expires == DateTime.MinValue, "demo cookie is browser-session-only");
    Check((await a.GetAsync("/Demo/Status")).StatusCode == HttpStatusCode.OK, "shared cookie authenticates on both hosts without an Identity account");
    var jarRetry = new CookieContainer(); using var retry = Browser(jarRetry);
    Check((await Submit(retry, "/Demo/Start", intent)).StatusCode == HttpStatusCode.Redirect && store.Starts == 1, "lost-response retry recovers same planner");
    var jarB = new CookieContainer(); using var b = Browser(jarB); var secondIntent = Guid.NewGuid();
    await Submit(b, "/Demo/Start", secondIntent); var second = store.Find(secondIntent);
    Check(first.OwnerId != second.OwnerId && first.Id != second.Id, "separate visitors have distinct session and owner identities");
    using var tab = Browser(jarA);
    Check((await tab.GetStringAsync("/Demo")).Contains(first.OwnerId.ToString()), "same browser tabs share the current temporary planner");
    var touched = store.Touches; clock.Advance(TimeSpan.FromMinutes(20));
    await a.GetAsync("/Demo/Status"); await a.GetAsync("/Demo/Status");
    Check(store.Touches == touched && store.Find(intent).LastActiveAtUtc == first.LastActiveAtUtc, "status and validation do not extend inactivity");
    Check((await Activity(a)).StatusCode == HttpStatusCode.OK && store.Find(intent).LastActiveAtUtc == clock.GetUtcNow(), "explicit activity extends inactivity");
    clock.Advance(TimeSpan.FromMinutes(11));
    Check((await b.GetAsync("/Demo/Status")).StatusCode == HttpStatusCode.Redirect, "idle visitor expires independently at website boundary");
    Check((await a.GetAsync("/Demo/Status")).StatusCode == HttpStatusCode.OK, "active visitor survives other visitor expiry");
    var replacement=await Intent(a,"/Demo/Restart");
    Check((await Submit(a, "/Demo/Restart", replacement)).StatusCode == HttpStatusCode.Redirect, "restart opens a fresh planner directly");
    Check(store.IsEnded(first.Id), "restart revokes previous server record");
    Check((await tab.GetStringAsync("/Demo")).Contains(store.Find(replacement).OwnerId.ToString()), "other browser tabs share the newly issued planner cookie");
    using var replay = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false }) { BaseAddress = apiUrl };
    replay.DefaultRequestHeaders.Add("Cookie", firstCookie);
    Check((await replay.GetAsync("/api/demo/status")).StatusCode == HttpStatusCode.Unauthorized, "copied old cookie cannot bypass server revocation");
    var fresh = store.Find(replacement);
    Check(fresh.OwnerId != first.OwnerId && store.Starts == 3, "fresh demo starts with a new owner");
    for (var i = 0; i < 5; i++) { clock.Advance(TimeSpan.FromMinutes(23)); Check((await Activity(a)).StatusCode == HttpStatusCode.OK, "activity before absolute limit"); }
    clock.Advance(TimeSpan.FromMinutes(5));
    Check((await a.GetAsync("/Demo/Status")).StatusCode == HttpStatusCode.Redirect, "absolute expiry wins even with recent activity");
    var jarC=new CookieContainer();using var c=Browser(jarC);var cIntent=await Intent(c);await Submit(c,"/Demo/Start",cIntent);
    var currentSession=store.Find(cIntent);var retainedCookie=jarC.GetCookies(webUrl)["Planner.Account"]!.Value;
    store.ReadUnavailable=true;
    using(var request=new HttpRequestMessage(HttpMethod.Get,"/Demo/Status"))
    {
        request.Headers.Accept.ParseAdd("application/json");using var unavailable=await c.SendAsync(request);
        Check(unavailable.StatusCode==HttpStatusCode.ServiceUnavailable&&(await unavailable.Content.ReadAsStringAsync()).Contains("demo-unavailable"),"store outage is 503 rather than confirmed expiry");
    }
    using(var unavailable=await c.GetAsync("/Demo"))
        Check(unavailable.StatusCode==HttpStatusCode.ServiceUnavailable&&!(await unavailable.Content.ReadAsStringAsync()).Contains("site.js"),"outage page cannot clear recovery drafts via signed-out layout scripts");
    store.ReadUnavailable=false;
    Check(jarC.GetCookies(webUrl)["Planner.Account"]!.Value==retainedCookie&&(await c.GetAsync("/Demo/Status")).IsSuccessStatusCode,"same visitor resumes after temporary outage");
    var restartIntent=await Intent(c,"/Demo/Restart");var beforeFailure=store.Starts;store.FailBeforeProvision=true;
    Check((await Submit(c,"/Demo/Restart",restartIntent)).Headers.Location?.ToString()=="/Demo?retry=true","failed restart offers recovery navigation");
    Check(!store.IsEnded(currentSession.Id)&&store.Starts==beforeFailure,"failed replacement preserves the old session and content");
    await Submit(c,"/Demo/Restart",restartIntent);currentSession=store.Find(restartIntent);
    Check(store.Starts==beforeFailure+1,"retry provisions exactly one replacement");
    var lostRestart=await Intent(c,"/Demo/Restart");store.FailAfterProvision=true;beforeFailure=store.Starts;
    await Submit(c,"/Demo/Restart",lostRestart);
    Check(store.IsEnded(currentSession.Id)&&store.Starts==beforeFailure+1,"ambiguous restart can commit without its cookie response");
    Check(await Intent(c)==lostRestart,"protected form intent survives missing restart acknowledgement");
    await Submit(c,"/Demo/Start",lostRestart);
    Check(store.Starts==beforeFailure+1&&(await c.GetStringAsync("/Demo")).Contains(store.Find(lostRestart).OwnerId.ToString()),"recovery reissues the committed replacement without duplicate seeding");
    var jarLost=new CookieContainer();using var lost=Browser(jarLost);var lostStart=await Intent(lost);store.FailAfterProvision=true;beforeFailure=store.Starts;
    await Submit(lost,"/Demo/Start",lostStart);await Submit(lost,"/Demo/Start",lostStart);
    Check(store.Starts==beforeFailure+1&&(await lost.GetAsync("/Demo/Status")).IsSuccessStatusCode,"lost initial-start response recovers exactly one seeded planner");
    currentSession=store.Find(lostRestart);store.FailEnd=true;
    Check((await Submit(c,"/Demo/End",Guid.NewGuid())).Headers.Location?.ToString()=="/Demo?endRetry=true"&&!store.IsEnded(currentSession.Id),"failed logout keeps current session available for an explicit retry");
    Check((await c.GetStringAsync("/Demo?endRetry=true")).Contains("Your demo is still open"),"logout recovery checks actual server state before confirming an end");
    await Submit(c,"/Demo/End",Guid.NewGuid());
    Check(store.IsEnded(currentSession.Id)&&(await c.GetAsync("/Demo/Status")).StatusCode==HttpStatusCode.Redirect,"successful logout revokes the server session and browser access");
    var ambiguousEnd=await Intent(c);await Submit(c,"/Demo/Start",ambiguousEnd);store.FailEndAfterCommit=true;
    await Submit(c,"/Demo/End",Guid.NewGuid());
    Check((await c.GetStringAsync("/Demo?endRetry=true")).Contains("Your demo has ended"),"lost logout acknowledgement resolves to confirmed ended state");
    var ordinary = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString())], "Test"));
    Check(!DemoTicket.IsDemo(ordinary), "ordinary account stays on Identity validation path");
    var bad = DemoTicket.Create(first); ((ClaimsIdentity)bad.Identity!).AddClaim(new(DemoTicket.Claim, Guid.NewGuid().ToString()));
    Check(!DemoTicket.TryRead(bad, out _, out _), "conflicting demo identifiers rejected");
    var disabled = new Planner.Api.Controllers.DemoController(store, new DemoOptions(), NullLogger<Planner.Api.Controllers.DemoController>.Instance);
    Check(await disabled.Start(new(Guid.NewGuid()), default) is NotFoundResult, "disabled API start is unavailable");
    var guarded = new Planner.Api.Controllers.DemoController(store, new DemoOptions { Enabled = true }, NullLogger<Planner.Api.Controllers.DemoController>.Instance) { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = ordinary } } };
    Check(await guarded.Start(new(Guid.NewGuid()), default) is ConflictObjectResult, "demo entry cannot replace an ordinary signed-in account");
    Console.WriteLine($"Passed {checks} demo HTTP, cookie, antiforgery, isolation-identity and lifecycle checks. SQL persistence is covered separately.");
}
finally { await web.StopAsync(); await api.StopAsync(); }

sealed class TestClock : TimeProvider
{
    private DateTimeOffset now = DateTimeOffset.UtcNow;
    public override DateTimeOffset GetUtcNow() => now;
    public void Advance(TimeSpan elapsed) => now += elapsed;
}
sealed class TestStore(TestClock clock) : IDemoSessionStore
{
    private readonly Dictionary<Guid, DemoSession> records = [];
    private readonly Dictionary<Guid, Guid> intents = [];
    private readonly HashSet<Guid> ended = [];
    public int Starts { get; private set; }
    public int Touches { get; private set; }
    public bool ReadUnavailable {get;set;}
    public bool FailBeforeProvision {get;set;}
    public bool FailAfterProvision {get;set;}
    public bool FailEnd {get;set;}
    public bool FailEndAfterCommit {get;set;}
    public DemoSession Find(Guid intent) => records[intents[intent]];
    public bool IsEnded(Guid id) => ended.Contains(id);
    public Task<DemoSession> StartAsync(Guid intent, CancellationToken token)
    {
        if (intents.TryGetValue(intent, out var id)) return Task.FromResult(records[id]);
        if(FailBeforeProvision){FailBeforeProvision=false;throw new TimeoutException();}
        var now = clock.GetUtcNow(); var session = new DemoSession(Guid.NewGuid(), Guid.NewGuid(), now, now, now.AddHours(2), 30, "fixture");
        records.Add(session.Id, session); intents.Add(intent, session.Id); Starts++;
        if(FailAfterProvision){FailAfterProvision=false;throw new TimeoutException();}
        return Task.FromResult(session);
    }
    public async Task<DemoSession> RestartAsync(Guid intent,Guid previousSession,Guid previousOwner,CancellationToken token)
    {
        if(intents.TryGetValue(intent,out var existing))return records[existing];
        if(FailBeforeProvision){FailBeforeProvision=false;throw new TimeoutException();}
        var failAfter=FailAfterProvision;FailAfterProvision=false;
        if(await ReadAsync(previousSession,previousOwner,false,token)is null)throw new InvalidOperationException("Old session expired");
        var next=await StartAsync(intent,token);ended.Add(previousSession);
        if(failAfter)throw new TimeoutException();return next;
    }
    public Task<DemoSession?> ReadAsync(Guid id, Guid owner, bool activity, CancellationToken token)
    {
        if(ReadUnavailable)throw new IOException("Fixture unavailable");
        if (!records.TryGetValue(id, out var session) || session.OwnerId != owner || ended.Contains(id) || session.EndsAtUtc <= clock.GetUtcNow()) return Task.FromResult<DemoSession?>(null);
        if (activity) { Touches++; session = session with { LastActiveAtUtc = clock.GetUtcNow() }; records[id] = session; }
        return Task.FromResult<DemoSession?>(session);
    }
    public Task EndAsync(Guid id, Guid owner, CancellationToken token) { if(FailEnd){FailEnd=false;throw new IOException();}if (records.TryGetValue(id, out var session) && session.OwnerId == owner) ended.Add(id);if(FailEndAfterCommit){FailEndAfterCommit=false;throw new IOException();} return Task.CompletedTask; }
    public Task<bool> CleanupOneAsync(CancellationToken token) => Task.FromResult(false);
}
