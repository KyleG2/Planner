// Service/contract regression checks with controlled stores; live SQL is a separate acceptance gate.
using System.Reflection;
using System.Text.Json;
using System.Net;
using System.Security.Claims;
using Planner.Business.Models.Plans;
using Planner.Business.Models.Entries;
using Planner.Business.Services;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Plans;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Schedule;
using Planner.DataAccess.Contracts.Routines;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Planner.Identity;

var checks=0;
void Check(bool value,string label){if(!value)throw new Exception(label);checks++;}
async Task Reject(Func<Task> run,string label){try{await run();throw new Exception("Expected rejection: "+label);}catch(ArgumentException){checks++;}}
var clock=new FixedClock(new(2026,11,19,12,0,0,TimeSpan.Zero));
var today=new DateOnly(2026,11,19);var version=Convert.ToBase64String(new byte[8]);
var settings=new PlannerSettingsData(false,"scotland",31,new byte[8],null,null);
var progression=new AssignmentSchedule {Repeat=true,WeekdayMask=31,Time="08:00",Progression=new(-15,2,"07:40"),
    ClockSteps=[new(today,"06:00")]};
progression.Validate(today,today.AddMonths(24));
Check(progression.ClockSteps==null,"Clients cannot set computed clock boundaries");
progression.ClockSteps=[new(today.AddDays(2),"07:45"),new(today.AddDays(4),"07:40")];
var shiftedAppointment=new PlannerEntryData {Type="A",Time="08:00",EndTime="09:00",SameTimeEveryDay=true,
    ScheduleOptions=JsonSerializer.Serialize(progression,JsonSerializerOptions.Web)};
var shiftedRules=new EntryRules(new PlannerEntrySnapshot(settings,[],[],[]),clock.GetUtcNow());
Check(shiftedRules.Times(shiftedAppointment,today.AddDays(2))==("07:45","08:45"),"Appointment duration follows gradual changes");
Check(shiftedRules.Times(shiftedAppointment,today.AddDays(6))==("07:40","08:40"),"Stop at the time limit");
progression.Progression=new(10,1,"07:40");
await Reject(()=>{progression.Validate(today,today.AddMonths(24));return Task.CompletedTask;},"Reject an earlier limit for a later change");
var entries=new EntryStore(new(settings,[],[],[
 new(){Id=1,Type="S",Title="Overdue task",CreatedDate=today.AddDays(-10),Date=today.AddDays(-1),IsScheduled=true,Version=version},
 new(){Id=2,Type="O",Title="Overdue list",CreatedDate=today.AddDays(-10),Date=today.AddDays(-2),IsScheduled=true,Version=version,Items=[new(Guid.NewGuid(),"One item",1,false)]},
 new(){Id=3,Type="T",Title="Recurring",CreatedDate=today.AddDays(-10),IsScheduled=true,IsRecurring=true,WeekdayMask=127,Version=version},
 new(){Id=4,Type="P",Title="Permanent",CreatedDate=today.AddDays(-10),Version=version,Items=[new(Guid.NewGuid(),"Persistent check",1,true)]},
 new(){Id=5,Type="S",Title="Completed",CreatedDate=today.AddDays(-10),Date=today.AddDays(-1),IsScheduled=true,CompletedAtUtc=clock.GetUtcNow().UtcDateTime,Version=version},
 new(){Id=6,Type="S",Title="Future",CreatedDate=today.AddDays(-10),Date=today.AddDays(1),IsScheduled=true,Version=version},
 new(){Id=7,Type="A",Title="Night appointment",CreatedDate=today.AddDays(-10),Date=today,IsScheduled=true,Time="22:00",EndTime="02:00",Location="Venue",Attendees="Friend",Version=version}
]));
var plans=new PlanStore();var routines=DispatchProxy.Create<IRoutineRepository,RoutineProxy>();var routineProxy=(RoutineProxy)(object)routines;
foreach(var id in new[]{1,2,9})routineProxy.Rows[id]=JsonSerializer.Deserialize<RoutineAggregateData>(JsonSerializer.Serialize(new{
 routine=new{id,name=id==9?"Gym":"Routine "+id,typeCode=id==9?"Gym":"Regular"},
 routineItems=id==9?Array.Empty<object>():[new {routineItemId=id*11,parentRoutineId=id,referencedRoutineId=9,position=1}],
 containerItems=Array.Empty<object>(),gymItems=Array.Empty<object>(),version}),PlanStore.Json)!;
var schedule=new ScheduleStore(new(settings,[],[],[
 new(1,"Routine 1","Regular",DateTime.UtcNow,null,null,127,null,0),
 new(2,"Routine 2","Regular",DateTime.UtcNow,null,null,127,null,0)],[]));
var trees=new PlanTreeService(plans,routines,entries);
var entryService=new PlannerEntryService(entries,clock,trees,plans);
var days=new DayPlanService(plans,trees,schedule,entries,entryService,clock);
var view=await days.GetAsync(today,default);
Check(view.Overdue!.Select(i=>i.Id).SequenceEqual(new[]{2,1}),"Only unfinished past one-offs appear, oldest first");
Check(view.Overdue!.All(i=>i.Date<today)&&view.Overdue![0].Url.Contains("date="),"Original dates and occurrence links retained");
Check(view.Items.Count(i=>i.Type=="Workout")==2,"Distinct parent placements expand separately");
var workouts=view.Items.Where(i=>i.Type=="Workout").ToArray();
var first=await days.OpenWorkoutAsync(new(today,workouts[0].Key),default);
Check(first==await days.OpenWorkoutAsync(new(today,workouts[0].Key),default),"Reopening a planned key resumes the same session");
Check(first!=await days.OpenWorkoutAsync(new(today,workouts[1].Key),default),"Same gym on the same day has independent planned keys");
await Reject(()=>days.OpenWorkoutAsync(new(today.AddDays(1),(awaitableKey(workouts[0].Key,today.AddDays(1)))),default),"Future workout creation restricted");
static string awaitableKey(string key,DateOnly date)=>key.Replace("2026-11-19",date.ToString("yyyy-MM-dd"));
plans.State=plans.State with {PermanentDates=[new(4,today,"13:15"),new(4,today.AddDays(1),null)]};
view=await days.GetAsync(today,default);
Check(view.Items.Single(i=>i.Type=="Permanent list") is {Id:4,Time:"13:15",CanCheck:false,Path:"permanent"},"Permanent list is a single timed link, not duplicated tasks");
Check((await days.GetAsync(today.AddDays(1),default)).Items.Single(i=>i.Type=="Permanent list").Time is null,"Each link has an independent optional time");
Check(entries.Data.Entries.Single(e=>e.Id==4).Items.Single().IsChecked,"Scheduling does not reset ongoing checks");
entries.ReadCount=0;
var listed=await entryService.SearchAsync(null,null,false,today,today,1,"scheduledTodos",default);
Check(listed.Items.Any(i=>i.Id==4),"Day manager discovers permanent-list links");
Check((await entryService.SearchAsync(null,null,false,null,null,1,"schedulable",default)).Items.Any(i=>i.Id==4),"Existing-list chooser includes permanent lists");
Check((await entryService.CalendarAsync(today,today,default)).Items.Any(i=>i.Id==4&&i.Time=="13:15"),"Calendar uses the same dated link");
Check(entries.ReadCount==3,"Search, picker and calendar each read one snapshot without fetching each list again");
Check(view.Items.Any(i=>i.Id==7&&i.CanCheck&&!i.IsLocked),"Attendance is available on the day");
var futureClock=new FixedClock(clock.GetUtcNow().AddDays(-1));
var futureView=await new DayPlanService(plans,trees,schedule,entries,entryService,futureClock).GetAsync(today,default);
Check(futureView.Items.Any(i=>i.Id==7&&i.IsLocked),"Future attendance remains locked");
plans.History[today]=JsonSerializer.SerializeToElement(view with {CapturedAtUtc=clock.GetUtcNow().UtcDateTime},PlanStore.Json);
clock.Now=clock.Now.AddDays(1);
entries.Data.Entries.Single(e=>e.Id==1).Title="Changed later";
routineProxy.Rows.Clear();
var frozen=await days.GetAsync(today,default);
Check(frozen.Items.Any(i=>i.Id==7&&i.CanCheck&&!i.IsLocked),"Captured attendance remains correctable");
var targetAppointment=frozen.Items.Single(i=>i.Id==7&&i.Kind=="E");
await days.CheckAsync(new(today,targetAppointment.Key,true),default);
Check(entries.LastAction is {Action:"Attend",Selected:true} && entries.LastAction.Date==today,"Correction checks attendance against its original date");
await days.CheckAsync(new(today,targetAppointment.Key,false),default);
Check(entries.LastAction is {Action:"Attend",Selected:false},"Attendance may be undone without deleting the appointment");
foreach(var age in new[]{5,6}){
    var cutoff=new DayPlanService(plans,trees,schedule,entries,entryService,new FixedClock(clock.GetUtcNow().AddDays(age-1)));
    Check((await cutoff.GetAsync(today,default)).Items.Single(i=>i.Id==7&&i.Kind=="E").CanCheck==(age==5),"Attendance correction boundary");
}
Check(frozen.HistoryStatus=="Captured"&&frozen.Items.Where(i=>i.Type!="Appointment / event").All(i=>i.IsLocked&&!i.CanCheck),"Past captured structure is read-only after source retirement");
Check(frozen.Items.Count(i=>i.Type=="Workout")==2&&frozen.Calendar!.Routines.Count==2,"Captured assignments survive source removal");
plans.State=plans.State with {HistoricalProgress=[new("E",7,today,"root",true,clock.Now.UtcDateTime)]};
entries.Data.Entries.Single(e=>e.Id==7).Title="Renamed after the captured date";
var corrected=await days.GetAsync(today,default);
Check(corrected.Items.Single(i=>i.Id==7&&i.Kind=="E")is {IsCompleted:true,Title:"Night appointment"},"Late recorded outcomes preserve the captured title and structure");
Check(corrected.Items.Single(i=>i.Id==7&&i.Kind=="E").CompletedAtUtc==clock.Now.UtcDateTime,"Late completion keeps its actual recording time");
Check((await days.GetAsync(today.AddDays(-1),default)).HistoryStatus=="Unavailable","Legacy gaps are not reconstructed from current definitions");
var calendar=await new ScheduleService(schedule,clock,null,plans).GetAsync(2026,11);
Check(calendar.Days.Single(d=>d.Date==today).HistoryStatus=="Captured"&&calendar.Days.Single(d=>d.Date==today).Routines.Count==2,"Month calendar uses captured routine assignments");
Check(calendar.Days.Single(d=>d.Date==today.AddDays(-1)).HistoryStatus=="Unavailable","Month calendar labels uncaptured history");
var estimates=await new ScheduleService(schedule,clock,null,plans).GetAsync(2026,11,includeEstimates:true);
Check(estimates.Days.Single(d=>d.Date==today).HistoryStatus=="Captured"&&estimates.Days.Single(d=>d.Date==today).Routines.Count==2,"Estimates never replace a captured day");
Check(estimates.Days.Single(d=>d.Date==today.AddDays(-1)) is {HistoryStatus:"Estimated",CanEdit:false,Routines.Count:2},"Missing history uses current routine rules only on explicit request and remains read-only");
Check((await entryService.CalendarAsync(today,today,default)).Items.Any(i=>i.Id==4),"Past permanent link remains captured independently of checklist state");
clock.Now=clock.Now.AddDays(-1);
var features=new PlanFeatureService(plans,entries,clock);
await features.ScheduleAsync(new(4,today,version,"09:30"),default);
Check(plans.LastAction=="ListDate"&&plans.Last.GetProperty("version").GetString()=="0x0000000000000000","List-date command carries validated source version");
await Reject(()=>features.ScheduleAsync(new(4,today.AddDays(-1),version),default),"Cannot silently rewrite historical link time");
await Reject(()=>features.ScheduleAsync(new(4,today,version,"25:90"),default),"Invalid link time rejected");
await Reject(()=>features.ListDatesAsync(7,default),"Only permanent lists have dated links");
await features.RetireAsync(new("R",9,version),default);
Check(!plans.Last.GetProperty("removeHistory").GetBoolean(),"Retirement defaults to retaining history");
await features.RetireAsync(new("E",7,version,true,version),default);
Check(plans.Last.GetProperty("removeHistory").GetBoolean(),"Remove everywhere is explicit");
var transfer=new TransferAppointment(7,today,today.AddDays(2),"Copy",version,version,Guid.NewGuid(),"23:00","01:00");
await features.TransferAsync(transfer,default);
var definition=plans.Last.GetProperty("definition");
Check(definition.GetProperty("date").GetString()=="2026-11-21"&&!definition.GetProperty("isRecurring").GetBoolean(),"Copy creates an independent dated definition");
Check(definition.GetProperty("time").GetString()!.StartsWith("23:00")&&definition.GetProperty("endTime").GetString()!.StartsWith("01:00"),"Edited overnight times retained");
Check(definition.GetProperty("location").GetString()=="Venue"&&definition.GetProperty("attendees").GetString()=="Friend","Owned appointment context retained");
Check(!definition.TryGetProperty("outcomes",out _),"Copied attendance cannot be inherited");
entries.Data.Entries.Single(e=>e.Id==7).Date=today.AddDays(4);
Check((await features.TransferAsync(transfer,default)).GetProperty("id").GetInt32()==99,"Lost-acknowledgement retry resolves before stale source validation");
clock.Now=clock.Now.AddDays(4);
Check((await features.TransferAsync(transfer,default)).GetProperty("id").GetInt32()==99,"Known transfer receipt can be confirmed after its destination date has passed");
clock.Now=clock.Now.AddDays(-4);
entries.Data.Entries.Single(e=>e.Id==7).Date=today;
entries.Data.Entries.Single(e=>e.Id==7).IsAllDay=true;
await features.TransferAsync(transfer with {Token=Guid.NewGuid()},default);
Check(plans.Last.GetProperty("definition").GetProperty("time").ValueKind==JsonValueKind.Null,"All-day transfer ignores clock fields");
await Reject(()=>features.TransferAsync(transfer with {Token=Guid.NewGuid(),Mode="Move",SourceDate=today.AddDays(-1)},default),"Move does not silently rewrite past history");
await Reject(()=>features.TransferAsync(transfer with {Token=Guid.Empty},default),"Transfer requires stable retry identity");
Check(new DayPlanService(plans,trees,schedule,entries,entryService,new FixedClock(new(2026,6,30,23,30,0,TimeSpan.Zero))).Today==new DateOnly(2026,7,1),"London daylight-saving cutoff defines the day");
var http=new DefaultHttpContext();var fakeHandler=new CookieHandler();
var accountClient=new Planner_App.Clients.AccountApiClient(new HttpClient(fakeHandler){BaseAddress=new("http://api.test")},new HttpContextAccessor{HttpContext=http});
Check(await accountClient.LoginAsync("demo","example-test-password",default),"MVC delegates login to API");
Check(fakeHandler.Path=="/api/account/login"&&http.Response.Headers.SetCookie.Count==2,"Only account and chunk cookies are relayed");
Check(!http.Response.Headers.SetCookie.Any(c=>c!.StartsWith("Other")),"Unrelated API cookies never enter the browser");
fakeHandler.Code=HttpStatusCode.Unauthorized;
Check(!await accountClient.LoginAsync("demo","wrong-example",default),"Generic credential failure remains failure");
fakeHandler.Code=HttpStatusCode.TooManyRequests;
Check(!await accountClient.LoginAsync("demo","wrong-example",default),"API rate limiting is respected");
var services=new ServiceCollection();
services.AddLogging();services.AddControllersWithViews();services.AddSingleton<IWebHostEnvironment>(new TestEnvironment());
services.AddSingleton<Microsoft.Extensions.Hosting.IHostEnvironment>(p=>p.GetRequiredService<IWebHostEnvironment>());
var config=new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?>{
 ["ConnectionStrings:PlannerDb"]="Server=unused.test;Database=NotUsedByTheseTests;Integrated Security=true;TrustServerCertificate=true",
 ["PlannerIdentity:KeyRingPath"]=Path.Combine(Path.GetTempPath(),"planner-test-keys")}).Build();
services.AddPlannerIdentity(config,new TestEnvironment(),api:true);
services.AddDataProtection().UseEphemeralDataProtectionProvider();
var memory=new MemoryUsers();services.AddSingleton<IUserStore<PlannerUser>>(memory);
using var provider=services.BuildServiceProvider();
using var scope=provider.CreateScope();
var accessor=scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
DefaultHttpContext Context(){
 var c=new DefaultHttpContext();c.RequestServices=scope.ServiceProvider;c.Request.Scheme="https";c.Request.Host=new("planner.test");c.Response.Body=new MemoryStream();accessor.HttpContext=c;return c;
}
var user=new PlannerUser {Id=Guid.NewGuid(),UserName="demo",NormalizedUserName="DEMO",SecurityStamp=Guid.NewGuid().ToString(),LockoutEnabled=true};
user.PasswordHash=new PasswordHasher<PlannerUser>().HashPassword(user,"example-test-password");memory.User=user;
var manager=scope.ServiceProvider.GetRequiredService<UserManager<PlannerUser>>();
var signIn=scope.ServiceProvider.GetRequiredService<SignInManager<PlannerUser>>();
var api=new Planner.Api.Controllers.AccountController(manager,signIn,new Planner.Identity.Demos.DemoOptions());
var loginContext=Context();api.ControllerContext=new(){HttpContext=loginContext};
var signed=await api.Login(new("demo","example-test-password"));
Check(signed is OkObjectResult&&loginContext.Response.Headers.SetCookie.Any(c=>c!.StartsWith("Planner.Account=")),"Actual API Identity login issues a protected account cookie");
var ticket=loginContext.Response.Headers.SetCookie.First(c=>c!.StartsWith("Planner.Account="))!.Split(';')[0];
Check((await api.Login(new("missing","wrong-example"))as UnauthorizedObjectResult)?.StatusCode==401,"Unknown account uses generic login failure");
user.IsEnabled=false;
Check(await api.Login(new("demo","example-test-password"))is UnauthorizedObjectResult,"Disabled account cannot authenticate");
user.IsEnabled=true;
for(var i=0;i<5;i++)Check(await api.Login(new("demo","wrong-example"))is UnauthorizedObjectResult,"Failed password is rejected");
Check(user.LockoutEnd>DateTimeOffset.UtcNow,"Actual Identity account lockout follows failed attempts");
Check(await api.Login(new("demo","example-test-password"))is UnauthorizedObjectResult,"Correct password cannot bypass lockout");
user.LockoutEnd=null;user.AccessFailedCount=0;
var cookieOptions=provider.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(IdentityConstants.ApplicationScheme);
var fetchContext=Context();fetchContext.Request.Headers["Sec-Fetch-Dest"]="empty";
await cookieOptions.Events.OnRedirectToLogin(new RedirectContext<CookieAuthenticationOptions>(fetchContext,
 new AuthenticationScheme(IdentityConstants.ApplicationScheme,null,typeof(CookieAuthenticationHandler)),cookieOptions,new AuthenticationProperties(),"https://planner.test/Account/Login"));
Check(fetchContext.Response.StatusCode==401&&fetchContext.Response.ContentType!.Contains("json"),"API/JSON expiry is 401 JSON rather than login HTML");
var identityOptions=provider.GetRequiredService<IOptions<IdentityOptions>>().Value;
Check(identityOptions.Lockout.MaxFailedAccessAttempts==5&&identityOptions.Lockout.DefaultLockoutTimeSpan==TimeSpan.FromMinutes(15),"Shared lockout protections retained");
Check(typeof(Planner.Api.Controllers.AccountController).GetMethod("Login")!.GetCustomAttributes().Any(a=>a.GetType().Name=="EnableRateLimitingAttribute"),"Backend credential endpoint has rate limiting");
Check(typeof(Planner_App.Controllers.AccountController).GetConstructors().Single().GetParameters().All(p=>!p.ParameterType.Name.Contains("UserManager")&&!p.ParameterType.Name.Contains("SignInManager")),"MVC credential path does not use account-store managers");
var mvcContext=Context();var mvc=new Planner_App.Controllers.AccountController(accountClient,new Planner.Identity.Demos.DemoOptions());
mvc.ControllerContext=new(){HttpContext=mvcContext};mvc.Url=new UrlHelper(new ActionContext(mvcContext,new RouteData(),new ActionDescriptor()));
fakeHandler.Code=HttpStatusCode.OK;
Check((await mvc.Login(new Planner_App.Controllers.AccountController.LoginInput(){Username="demo",Password="example-test-password",ReturnUrl="https://outside.test/"}))is LocalRedirectResult{Url:"/"},"MVC return destination remains local");
var antiforgery=provider.GetRequiredService<Microsoft.AspNetCore.Antiforgery.IAntiforgery>();
var anonymous=Context();var tokens=antiforgery.GetAndStoreTokens(anonymous);
var antiCookie=anonymous.Response.Headers.SetCookie.First(c=>c!.StartsWith("Planner.Antiforgery="))!.Split(';')[0];
async Task<bool> ValidateWrite(bool includeTokens){
 var c=Context();c.Request.Method="POST";
 if(includeTokens){c.Request.Headers.Cookie=antiCookie;c.Request.Headers["RequestVerificationToken"]=tokens.RequestToken;}
 var filterContext=new Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext(new ActionContext(c,new RouteData(),new ActionDescriptor()),[]);
 await new Planner.Api.Infrastructure.ApiAntiforgeryFilter(antiforgery).OnAuthorizationAsync(filterContext);
 return filterContext.Result is null;
}
Check(!await ValidateWrite(false),"API cookie-authenticated mutations reject missing antiforgery");
Check(await ValidateWrite(true),"Anonymous API login accepts its valid antiforgery cookie/token pair");
async Task<bool> CookieAccepted(bool enabled){
 user.IsEnabled=enabled;
 using var validationScope=provider.CreateScope();
 var c=new DefaultHttpContext{RequestServices=validationScope.ServiceProvider};c.Request.Scheme="https";c.Request.Host=new("planner.test");c.Request.Headers.Cookie=ticket;c.Response.Body=new MemoryStream();
 validationScope.ServiceProvider.GetRequiredService<IHttpContextAccessor>().HttpContext=c;
 return (await c.AuthenticateAsync(IdentityConstants.ApplicationScheme)).Succeeded;
}
Check(await CookieAccepted(true),"Backend-issued cookie authenticates through shared ticket configuration");
Check(!await CookieAccepted(false),"Disabled account invalidates its existing cookie on the next request");
user.IsEnabled=true;user.SecurityStamp=Guid.NewGuid().ToString();
Check(!await CookieAccepted(true),"Security-stamp reset invalidates the previous cookie");
mvcContext.User=new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier,user.Id.ToString())],"Test"));
Check(mvc.Login("/Todos/Create")is LocalRedirectResult,"Normal authenticated login navigation retains its shortcut");
var reauthentication=(ViewResult)mvc.Login("/Todos/Create",true);
Check(reauthentication.Model is Planner_App.Controllers.AccountController.LoginInput{Reauthenticate:true}&&mvc.ViewData["PlannerReauth"]is true,"Reauthentication forces a credential form and preserves the draft marker");
fakeHandler.Code=HttpStatusCode.Unauthorized;
var failedReauthentication=(ViewResult)await mvc.Login(new Planner_App.Controllers.AccountController.LoginInput{Username="demo",Password="wrong-example",ReturnUrl="/Todos/Create",Reauthenticate=true});
Check(failedReauthentication.Model is Planner_App.Controllers.AccountController.LoginInput{Reauthenticate:true,Password:""}&&mvc.ViewData["PlannerReauth"]is true,"A failed reauthentication keeps the preservation flag and clears the password");
var publicOptions=new Planner.Identity.Demos.DemoOptions{Enabled=true};
var publicApi=new Planner.Api.Controllers.AccountController(manager,signIn,publicOptions);
Check(await publicApi.Login(new("demo","example-test-password"))is NotFoundResult,"Public demo deployment disables reusable-password login");
var publicMvc=new Planner_App.Controllers.AccountController(accountClient,publicOptions);
Check(publicMvc.Login("/")is RedirectToActionResult{ControllerName:"Demo"},"Public demo login page directs visitors to account-free entry");
var dayContract=System.Text.Json.JsonSerializer.Deserialize<Planner_App.Models.Schedule.ScheduleDay>(
 """{"date":"2026-11-19","historyStatus":"Unavailable","routines":[],"excludedRoutines":[]}""",
 new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
Check(dayContract.HistoryStatus=="Unavailable","MVC retains the API calendar historical-status contract");
Console.WriteLine(checks+" plan-feature and account-boundary checks passed.");

sealed class FixedClock(DateTimeOffset now):TimeProvider {public DateTimeOffset Now=now;public override DateTimeOffset GetUtcNow()=>Now;}
sealed class EntryStore(PlannerEntrySnapshot data):IPlannerEntryRepository {
 public PlannerEntrySnapshot Data=data;
 public int ReadCount;
 public Task<PlannerEntrySnapshot> GetAsync(int? id,CancellationToken token=default){
    ReadCount++;
    return Task.FromResult(id is null?Data:Data with {Entries=Data.Entries.Where(e=>e.Id==id).ToArray()});
 }
 public Task<int> SaveAsync(int? id,Guid creationToken,byte[]? version,byte[] calendarVersion,EntryDefinition definition,CancellationToken token=default)=>throw new NotSupportedException();
 public EntryActionData? LastAction;
 public Task ActionAsync(int id,EntryActionData action,CancellationToken token=default){LastAction=action;return Task.CompletedTask;}
}
sealed class ScheduleStore(ScheduleData data):IScheduleRepository {
 public Task<ScheduleData> GetAsync(DateOnly start,DateOnly end,CancellationToken cancellationToken=default)=>Task.FromResult(data);
 public Task EditAsync(ScheduleEditData edit,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
 public Task ReplaceBankHolidaysAsync(IReadOnlyList<BankHolidayImportData> holidays,CancellationToken cancellationToken=default)=>throw new NotSupportedException();
}
public class RoutineProxy:DispatchProxy {
 public Dictionary<int,RoutineAggregateData> Rows=[];
 protected override object? Invoke(MethodInfo? method,object?[]? args)=>method!.Name=="GetByIdAsync"?Task.FromResult(Rows.GetValueOrDefault((int)args![0]!)):throw new NotSupportedException(method.Name);
}
sealed class PlanStore:IPlanRepository {
 public static readonly JsonSerializerOptions Json=new(JsonSerializerDefaults.Web);
 public PlanStateData State=new([],[],[]);public Dictionary<DateOnly,JsonElement> History=[];public Dictionary<string,int> Sessions=[];public Dictionary<Guid,JsonElement> Transfers=[];
 public string LastAction="";public JsonElement Last;
 public Task<PlanStateData> GetAsync(CancellationToken token=default)=>Task.FromResult(State);
 public Task<int> SaveAsync(PlanTimingData data,string sourceVersion,IReadOnlyList<PlanOrderData> orders,CancellationToken token)=>throw new NotSupportedException();
 public Task<int> CheckAsync(string kind,int id,DateOnly origin,string path,bool selected,CancellationToken token)=>throw new NotSupportedException();
 public Task<int> OpenWorkoutAsync(int routineId,DateOnly date,string sessionKey,CancellationToken token){
  if(!Sessions.ContainsKey(sessionKey)){if(date!=new DateOnly(2026,11,19))throw new ArgumentException("Today only.");Sessions[sessionKey]=Sessions.Count+100;}
  return Task.FromResult(Sessions[sessionKey]);
 }
 public Task<JsonElement> FeatureAsync(string action,object payload,CancellationToken token){
  var value=JsonSerializer.SerializeToElement(payload,Json);
  if(action=="History")return Task.FromResult(History.TryGetValue(value.GetProperty("date").Deserialize<DateOnly>(),out var captured)?captured:JsonSerializer.SerializeToElement<object?>(null));
  if(action=="HistoryRange")return Task.FromResult(JsonSerializer.SerializeToElement(History.Select(p=>new {date=p.Key,content=p.Value}),Json));
  if(action=="TransferResult"){var found=Transfers.GetValueOrDefault(value.GetProperty("token").GetGuid());return Task.FromResult(found.ValueKind==JsonValueKind.Undefined?JsonSerializer.SerializeToElement<object?>(null):found);}
  LastAction=action;Last=value.Clone();var answer=JsonSerializer.SerializeToElement(new{id=99});
  if(action=="Transfer")Transfers[value.GetProperty("token").GetGuid()]=answer;
  return Task.FromResult(answer);
 }
}
sealed class CookieHandler:HttpMessageHandler {
 public string Path="";public HttpStatusCode Code=HttpStatusCode.OK;
 protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token){
  Path=request.RequestUri!.AbsolutePath;var r=new HttpResponseMessage(Code);
  r.Headers.TryAddWithoutValidation("Set-Cookie",new[]{"Planner.Account=ticket; path=/; httponly","Planner.AccountC1=chunk; path=/","Other=do-not-relay; path=/"});return Task.FromResult(r);
 }
}


sealed class TestEnvironment:IWebHostEnvironment {
 public string EnvironmentName{get;set;}="Development";public string ApplicationName{get;set;}="Planner.Tests";
 public string ContentRootPath{get;set;}=Path.GetTempPath();public IFileProvider ContentRootFileProvider{get;set;}=new NullFileProvider();
 public string WebRootPath{get;set;}=Path.GetTempPath();public IFileProvider WebRootFileProvider{get;set;}=new NullFileProvider();
}
sealed class MemoryUsers:IUserPasswordStore<PlannerUser>,IUserLockoutStore<PlannerUser>,IUserSecurityStampStore<PlannerUser> {
 public PlannerUser User=null!;
 public void Dispose(){}
 public Task<string> GetUserIdAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.Id.ToString());
 public Task<string?> GetUserNameAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.UserName);
 public Task SetUserNameAsync(PlannerUser u,string? n,CancellationToken t){u.UserName=n;return Task.CompletedTask;}
 public Task<string?> GetNormalizedUserNameAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.NormalizedUserName);
 public Task SetNormalizedUserNameAsync(PlannerUser u,string? n,CancellationToken t){u.NormalizedUserName=n;return Task.CompletedTask;}
 public Task<IdentityResult> CreateAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(IdentityResult.Success);
 public Task<IdentityResult> UpdateAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(IdentityResult.Success);
 public Task<IdentityResult> DeleteAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(IdentityResult.Success);
 public Task<PlannerUser?> FindByIdAsync(string id,CancellationToken t)=>Task.FromResult<PlannerUser?>(User.Id.ToString()==id?User:null);
 public Task<PlannerUser?> FindByNameAsync(string name,CancellationToken t)=>Task.FromResult<PlannerUser?>(User.NormalizedUserName==name?User:null);
 public Task SetPasswordHashAsync(PlannerUser u,string? h,CancellationToken t){u.PasswordHash=h;return Task.CompletedTask;}
 public Task<string?> GetPasswordHashAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.PasswordHash);
 public Task<bool> HasPasswordAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.PasswordHash is not null);
 public Task<DateTimeOffset?> GetLockoutEndDateAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.LockoutEnd);
 public Task SetLockoutEndDateAsync(PlannerUser u,DateTimeOffset? d,CancellationToken t){u.LockoutEnd=d;return Task.CompletedTask;}
 public Task<int> IncrementAccessFailedCountAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(++u.AccessFailedCount);
 public Task ResetAccessFailedCountAsync(PlannerUser u,CancellationToken t){u.AccessFailedCount=0;return Task.CompletedTask;}
 public Task<int> GetAccessFailedCountAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.AccessFailedCount);
 public Task<bool> GetLockoutEnabledAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.LockoutEnabled);
 public Task SetLockoutEnabledAsync(PlannerUser u,bool e,CancellationToken t){u.LockoutEnabled=e;return Task.CompletedTask;}
 public Task SetSecurityStampAsync(PlannerUser u,string s,CancellationToken t){u.SecurityStamp=s;return Task.CompletedTask;}
 public Task<string?> GetSecurityStampAsync(PlannerUser u,CancellationToken t)=>Task.FromResult(u.SecurityStamp);
}
