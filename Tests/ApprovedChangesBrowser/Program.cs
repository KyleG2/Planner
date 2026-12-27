// Render actual Razor pages against synthetic, read-only HTTP responses. Browser mutations are
// intercepted by verify.cjs, never sent to an account or database.
using System.Net;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity.Demos;
using Planner_App.Clients;
using Planner_App.Clients.Entries;
using Planner_App.Clients.Routines;
using Planner_App.Clients.Schedule;
using Planner_App.Clients.Workouts;
using Planner_App.Controllers;

#pragma warning disable ASP0014
var destination=Path.GetFullPath(args[0]);Directory.CreateDirectory(destination);
var builder=WebApplication.CreateBuilder();
builder.Services.AddDataProtection().UseEphemeralDataProtectionProvider();builder.Services.AddAuthorization();
builder.Services.AddControllersWithViews().AddApplicationPart(typeof(DraftsController).Assembly);
var client=new HttpClient(new FixtureResponses()){BaseAddress=new Uri("https://changes.fixture/")};
builder.Services.AddSingleton(new PlannerJsonClient(client));builder.Services.AddSingleton(new PlannerEntryApiClient(client));
builder.Services.AddSingleton(new WorkoutApiClient(client));builder.Services.AddSingleton(new ScheduleApiClient(client));builder.Services.AddSingleton<IRoutineApiClient>(new RoutineApiClient(client));
builder.Services.AddSingleton(new DemoOptions { Enabled = true });
var demoSession=new DemoSession(Guid.NewGuid(),Guid.NewGuid(),DateTimeOffset.UtcNow.AddMinutes(-5),DateTimeOffset.UtcNow,DateTimeOffset.UtcNow.AddHours(2),30,"fixture");
var demoFixture=false;
var app=builder.Build();
app.Use(async(c,next)=>{if(demoFixture){c.User=DemoTicket.Create(demoSession);c.Items[DemoTicket.ContextKey]=demoSession;}else c.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,"changes-test-user")],"Fixture"));await next();});
app.UseRouting();app.UseAuthorization();app.UseEndpoints(r=>r.MapControllerRoute("default","{controller=Home}/{action=Index}/{id?}"));
var pipeline=((IApplicationBuilder)app).Build();
foreach(var (route,name) in new[]{("/Routines/Search","library"),("/Routines/Search?page=2","library-more"),("/Todos/Search","todo-library"),("/Schedule","calendar"),("/Schedule/Day?date=2026-11-24","edit-day"),("/Todos/Create","todos"),("/Routines/Create","routine-create"),("/Routines/Details/3","empty-routine"),("/Drafts/Edit?kind=R&sourceId=1","draft"),("/Drafts/Edit?kind=E&type=S","single-draft"),("/Workouts/Log/1","workout"),("/Workouts/Previous?kind=strength","history"),("/Plans/Day","day-plan"),("/Settings","settings"),("/Todos/Details/1?returnUrl=%2FTodos%2FSearch%3Fname%3DPhone","todo-detail"),("/Todos/Details/2","completed-list"),("/Todos/Details/3","empty-list"),("/Habits/Log?year=2026&month=11","habits"),
    ("/Schedule","demo-calendar"),("/Schedule/Day?date=2026-11-24","demo-schedule-day"),("/Plans/Day","demo-day-plan"),("/Routines/Search","demo-routine-search"),("/Routines/Details/3","demo-routine-detail"),("/Todos/Search","demo-todo-search"),("/Todos/Details/1","demo-todo-detail"),("/Habits/Log","demo-habits"),("/Workouts/Log/1","demo-workout"),("/Settings","demo-settings")}){
    demoFixture=name.StartsWith("demo-",StringComparison.Ordinal);
    await using var scope=app.Services.CreateAsyncScope();using var body=new MemoryStream();
    var context=new DefaultHttpContext{RequestServices=scope.ServiceProvider};
    context.Request.Method="GET";context.Request.Scheme="https";context.Request.Host=new HostString("changes.fixture");
    var parts=route.Split('?',2);context.Request.Path=parts[0];context.Request.QueryString=parts.Length==2?new QueryString("?"+parts[1]):QueryString.Empty;context.Response.Body=body;
    await pipeline(context);
    if(context.Response.StatusCode!=200)throw new Exception(route+" failed: "+context.Response.StatusCode);
    await File.WriteAllBytesAsync(Path.Combine(destination,name+".html"),body.ToArray());
    Console.WriteLine("Rendered "+name);
}
sealed class FixtureResponses:HttpMessageHandler{
    static object[] CalendarDays()=>Enumerable.Range(0,42).Select(i=>{
        var date=new DateOnly(2026,10,26).AddDays(i);
        var count=i switch{0=>6,1=>0,2=>2,3=>3,4=>1,5=>0,6=>3,_=>1};
        return (object)new{date,isHoliday=i==8,isWorkday=i%7<5&&i!=8,manualHoliday=false,workdayOverride=(bool?)null,
            bankHolidayName=i==8?"A longer bank holiday name to exercise calendar sizing":null,canEdit=true,historyStatus="Live",
            routines=Enumerable.Range(0,count).Select(n=>new{id=100+i*10+n,name="Routine "+(n+1),typeCode=n%2==0?"Regular":"Gym",createdOnUtc="2026-10-01T00:00:00Z",manualDateCount=0}).ToArray(),excludedRoutines=Array.Empty<object>()};
    }).ToArray();

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
        if(request.Method!=HttpMethod.Get)throw new Exception("Fixture renderer attempted a mutation");
        object result=request.RequestUri!.AbsolutePath switch{
            "/api/schedule"=>new {month="2026-11-01",today="2026-11-24",maxDate="2028-11-30",settings=new {bankHolidaysAreDaysOff=false,bankHolidayRegion="scotland",workWeekMask=31,version="AAAAAAAAAAE="},days=CalendarDays(),managedRoutines=new[]{new{id=1,name="Morning",typeCode="Regular",weekdayMask=1,weekdayMode="A",dayKind="W"}}},
            "/api/routines"=>new {
                items=Enumerable.Range(request.RequestUri.Query.Contains("page=2")?13:1,12)
                    .Select(id=>new{id,name="Routine "+id,typeCode="Regular",createdOnUtc="2026-11-24T20:00:00Z"}),
                pageNumber=request.RequestUri.Query.Contains("page=2")?2:1,pageSize=12,totalCount=24,totalPages=2},
            "/api/entries"=>new {items=Enumerable.Range(1,12).Select(id=>new{id,title="List "+id,type="R",isActive=true}),
                context=new {today="2026-11-24",maxDate="2028-11-30"},pageNumber=1,totalCount=13,totalPages=2},
            "/api/entries/2"=>new {entry=new {id=2,title="Shopping checklist",type="R",version="AAAAAAAAAAE=",isScheduled=false,isRecurring=true},
                context=new {today="2026-11-24",maxDate="2028-11-30",calendarVersion="AAAAAAAAAAE="},isActive=false,isLocked=true,isTemplate=false,
                items=new[]{new{id=Guid.Parse("f5c9ddb1-1234-4eab-a983-d14f7a79b1e5"),text="Milk",position=1,isChecked=true}}},
            "/api/entries/1"=>new {entry=new {id=1,title="Phone dentist",type="S",version="AAAAAAAAAAE=",date="2026-11-24",items=Array.Empty<object>(),isScheduled=true},
                context=new {today="2026-11-24",maxDate="2028-11-30",calendarVersion="AAAAAAAAAAE="},occurrenceDate="2026-11-24",isLocked=false,isTemplate=false,items=Array.Empty<object>()},
            "/api/entries/3"=>new {entry=new {id=3,title="Reading list",type="P",version="AAAAAAAAAAE=",isScheduled=false,items=Array.Empty<object>()},
                context=new {today="2026-11-24",maxDate="2028-11-30",calendarVersion="AAAAAAAAAAE="},isLocked=false,isTemplate=false,items=Array.Empty<object>()},
            "/api/routines/3"=>new {routine=new {id=3,name="New gym routine",typeCode="Gym",createdOnUtc="2026-11-24T20:00:00Z"},
                routineItems=Array.Empty<object>(),containerItems=Array.Empty<object>(),gymItems=Array.Empty<object>(),version="AAAAAAAAAAE="},
            "/api/workouts/options"=>new {exercises=new[]{new{id=1,name="Press"},new{id=2,name="Row"}},routines=Array.Empty<object>()},
            "/api/workouts/1"=>new {header=new {id=1,title="Fixture workout",createdOnUtc="2026-11-24T20:00:00Z",timeZoneId="Europe/London",localDate="2026-11-24",startedAtUtc="2026-11-24T20:00:00Z",finishedAtUtc=(string?)null,linkedRoutineId=(int?)null,linkedRoutineName=(string?)null,isFinalized=false,version="AAAAAAAAAAE=",locksAtUtc="2099-11-25T20:00:00Z",isLocked=false,serverNowUtc="2026-11-24T20:05:00Z",linkedRoutineExists=false},
                items=new[]{new{id=Guid.Parse("11111111-1111-4111-8111-111111111111"),exerciseId=1,exerciseName="Press",position=1,setCount=1,allowDropsets=false,sets=new[]{new{setNumber=1,reps=8,weight=20}},restSeconds=60},new{id=Guid.Parse("22222222-2222-4222-8222-222222222222"),exerciseId=2,exerciseName="Row",position=2,setCount=1,allowDropsets=false,sets=new[]{new{setNumber=1,reps=12,weight=10}},restSeconds=60}},startedTime="20:00",finishedTime=(string?)null,durationMinutes=(int?)null},
            _=>new {today="2026-11-24",maxDate="2036-11-24",calendarVersion="AAAAAAAAAAE="}
        };
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK){Content=new StringContent(JsonSerializer.Serialize(result),Encoding.UTF8,"application/json")});
    }
}
