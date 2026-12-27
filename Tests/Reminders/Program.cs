using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Planner.Api.Controllers;
using Planner.Business.Models.Plans;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Schedule;
using Planner.DataAccess.Contracts.Plans;
using Planner.Api.Infrastructure;
using System.Security.Cryptography;
using System.Text.Json;
using WebPush;

var count = 0;
void Check(bool ok,string message)
{
    if (!ok) throw new Exception(message);
    count++;
}

var folder = Directory.CreateTempSubdirectory();
try
{
    var settings = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string?> {
        ["PlannerPush:Directory"] = folder.FullName
    }).Build();
    var protection = new EphemeralDataProtectionProvider();
    ReminderStore Open() => new(settings,new TestHost(),protection);
    var store = Open();
    var owner = Guid.NewGuid();
    var rule = new Reminder(owner,"R",3,null,new TimeOnly(9,30));
    var now = DateTimeOffset.Parse("2026-06-11T08:30:00Z");
    var day = new DateOnly(2026,6,11);
    var step = new Placement("root/r1/a","Tea",["Kitchen"],645,false,false);
    var after = new Placement("root/b","Clean up",[],null,true,false);
    var plan = new ReminderPlan("R",3,day,"Morning routine",645,true,true,false,[step,after]);
    var notice = ReminderSchedule.Expand(plan,rule).Single();
    Check(notice.Slot == day.ToDateTime(new(9,30)),"Fixed UK time");
    Check(ReminderSchedule.Expand(plan with { Scheduled=false },rule).Length==0,"Hidden day");
    Check(ReminderSchedule.Expand(plan with { Completed=true },rule).Length==0,"Completed work");
    var timed = rule with {Time=null,Mode="timed",Before=0,IncludeStart=true};
    var choices = timed with { Mode="selected",Before=null,IncludeStart=false,
        Items=[new(step.Path,Before:15),new(after.Path,new(12,30))] };
    Check(ReminderSchedule.Validate(choices,plan)==null,"Relative and absolute selected reminders");
    Check(ReminderSchedule.Validate(choices with { Items=[new(after.Path,Before:0)] },plan)!=null,"No inferred time");
    Check(ReminderSchedule.Validate(choices with { Items=[new("missing",Before:0)] },plan)!=null,"Stale placement");
    Check(ReminderSchedule.Validate(choices with { Items=[new(step.Path,Before:0),new(step.Path,Before:5)] },plan)!=null,"Reject duplicate");
    Check(ReminderSchedule.Validate(timed,plan with {HasItems=false})!=null,"Whole only on a single plan");
    Check(ReminderSchedule.Validate(timed with {Before=1440},plan)!=null,"Advance limit");
    var selected = ReminderSchedule.Expand(plan,choices);
    Check(selected.Length==2 && selected[0].Slot.Hour==10 && selected[0].Slot.Minute==30 &&
        selected[1].Slot.Hour==12 && selected[1].Key=="R:3:2026-06-11:root/b","Per-item clocks and targets");
    var group = ReminderSchedule.Expand(plan with {Items=[step,step with {Path="root/r2/a",Title="Toast"},after]},timed).Single();
    Check(group.Count==2 && group.Body.Contains("Plan starts") && group.Body.Contains("Toast"),"Group a coinciding start and timed steps");
    Check(ReminderSchedule.Expand(plan with {Items=[step with {Done=true},after]},choices).Single().Title=="Clean up","Skip completed steps");
    Check(ReminderSchedule.Expand(plan with {Items=[after]},timed with {IncludeStart=false}).Length==0,"Skip immediate steps");
    var next = ReminderSchedule.Expand(plan with {Origin=day.AddDays(1),Items=[step with {Minute=10},after]},choices).First();
    Check(next.Slot==day.ToDateTime(new(23,55)) && next.Target==day.AddDays(1),"Previous evening alert links to tomorrow");
    var overnight = ReminderSchedule.Expand(plan with {Items=[step with {Minute=1480}]},choices).Single();
    Check(overnight.Slot==day.AddDays(1).ToDateTime(new(0,25)) && overnight.Target==day.AddDays(1),"Overnight step");
    Check(ReminderSchedule.Expand(plan with {Items=[after]},choices).Single().Key!.EndsWith(after.Path),"Deleted step ignored");
    Check(ReminderSchedule.Expand(plan with {Start=710},rule with {Time=null,Before=10}).Single().Slot==day.ToDateTime(new(11,40)),"Follow changed start");
    var overnightQuick=new PlanNode{Type="Routine",Start=1500,Children=[
        new(){Key="x",Type="Step"},new(){Key="b",Type="Step"}]};
    var following=ReminderSchedule.Placements(overnightQuick,_=>false);
    var fixedAfter=ReminderSchedule.Expand(plan with {Items=following},choices).Single();
    Check(fixedAfter.Target==day.AddDays(1) && fixedAfter.Slot==day.AddDays(1).ToDateTime(new(12,30)),
        "Clock on an immediate follow-up respects the anchor day");
    var config=new PlannerSettingsData(false,"England",31,[],null,null);
    var routine=new ScheduledRoutineData(3,"Morning","Regular",default,null,null,127,null,1);
    var calendar=new ScheduleData(config,[],[],[routine],[new(3,day,true,true,"08:00"),new(3,day.AddDays(1),false)]);
    var tree=new PlanNode{Type="Routine",Title="Morning",Start=420,Children=[
        new(){Key="r1",Type="Container",Title="Kitchen",Start=435,Children=[
            new(){Key="a",Title="Tea",Type="Step"},new(){Key="b",Title="Toast",Type="Step"}]}]};
    var data=new PlanStateData([], [new("R",3,day,step.Path,default,1)],[]);
    var occurrence=ReminderProjection.Routine(data,calendar,routine,tree,day)!;
    var inherited=new PlanNode{Children=[new(){Key="r1",Type="Container",Children=[
        new(){Type="Step",Start=420},new(){Type="Step",Start=445}]}]};
    var moved=ReminderProjection.Routine(data,calendar,routine with {ScheduleOptions=
        System.Text.Json.JsonSerializer.Serialize(new { containerShifts=new[]{new {key="r1",minutes=10,from=day,single=true}} })},inherited,day)!;
    Check(moved.Start==480 && moved.Items[0].Minute==490 && moved.Items[1].Minute==515,
        "Inferred start, occurrence and container shifts feed item reminders");
    Check(occurrence.Start==480 && occurrence.Items[0].Minute==495 && occurrence.Items[0].Done &&
        occurrence.Items[0].Parents.Single()=="Kitchen" && occurrence.Items[1].After && occurrence.Items[1].Minute==null,
        "Date-specific nested quick sequence and completion");
    Check(ReminderProjection.Routine(data,calendar,routine,tree,day.AddDays(1))==null,"Routine exclusion");
    var later=ReminderProjection.Routine(data,calendar,routine,tree,day.AddDays(2))!;
    Check(later.Start==420 && later.Items[0].Minute==435 && !later.Items[0].Done,"Next occurrence has independent clock and progress");
    var firstId=Guid.NewGuid();
    var secondId=Guid.NewGuid();
    var list=new PlannerEntryData { Id=5,Title="Packing",Type="R",CreatedDate=day,IsScheduled=true,IsRecurring=true,
        Time="07:30",WeekdayMask=127,Dates=[new(day,true,true,"10:00"),new(day.AddDays(1),false)],
        Items=[new(firstId,"Wallet",0,false),new(secondId,"Keys",1,false)],Progress=[new(day,firstId)] };
    var snapshot=new PlannerEntrySnapshot(config,[],[],[list]);
    data.Timings.Add(new(){Kind="E",Id=5,Times=new(){["root"]=450,["i"+firstId]=450,["i"+secondId]=470}});
    ReminderPlan Entry(DateOnly d)=>ReminderProjection.Entries(data,snapshot,5,d,d,true,now).Single();
    var shifted=Entry(day);
    Check(shifted.Items[0].Done && shifted.Items[1].Minute==620 && !shifted.Completed,"List override shifts remaining item");
    Check(!Entry(day.AddDays(1)).Scheduled && !Entry(day.AddDays(2)).Items[0].Done && Entry(day.AddDays(2)).Items[1].Minute==470,
        "List skips hidden date then restores base times and progress");
    list.Type="P"; list.IsRecurring=false; list.Time=null;
    data=data with {PermanentDates=[new(5,day,"13:00")]};
    var permanent=Entry(day);
    Check(permanent.Start==780 && permanent.Items.All(i=>i.Minute==null) &&
        ReminderSchedule.Expand(permanent,choices with { Items=[new(permanent.Items[0].Path,new(9,0))] }).Single().Key!.EndsWith(":permanent"),
        "Permanent list keeps its shared checklist and date link");
    var rules = new List<Reminder>{rule};
    var future=timed with {Date=day,Future=true};
    var muted=rule with {Date=day.AddDays(1),Time=null};
    ReminderSchedule.Save(rules,muted,false);
    ReminderSchedule.Save(rules,future,false);
    Check(ReminderSchedule.Resolve(rules,day.AddDays(-1))==rule && ReminderSchedule.Resolve(rules,day)==future &&
        ReminderSchedule.Resolve(rules,day.AddDays(1))!.Off && ReminderSchedule.Resolve(rules,day.AddDays(2))==future,"Effective dates and mute exception");
    ReminderSchedule.Save(rules,muted,true);
    Check(ReminderSchedule.Resolve(rules,day.AddDays(1))==future,"Restore inheritance");
    ReminderSchedule.Save(rules,rule,false);
    Check(rules.Single()==rule,"Reset series");
    var old=JsonSerializer.Deserialize<Reminder>(JsonSerializer.Serialize(new {rule.Owner,rule.Kind,rule.Id,rule.Date,rule.Time}));
    Check(old==rule,"Older saved rules remain fixed");
    var receipt = new Receipt(new(owner,"synthetic","",""),"R",3,day,notice.Slot);
    var message = JsonDocument.Parse(ReminderSender.Payload(notice,receipt,false)).RootElement;
    Check(message.GetProperty("title").GetString()=="Morning routine" &&
        message.GetProperty("body").GetString()!.Contains("10:45"),"Routine parent name and scheduled time");
    var listNotice=ReminderSchedule.Expand(plan with {Kind="E",Title="Weekend chores",Start=840},rule with {Kind="E"}).Single();
    var listMessage = ReminderSender.Payload(listNotice,receipt with {Kind="E"},false);
    Check(listMessage.Contains("Weekend chores") && listMessage.Contains("14:00") &&
        !listMessage.Contains("Morning routine"),"Correct parent type for overlapping IDs");
    var hidden = JsonDocument.Parse(ReminderSender.Payload(group,receipt,true)).RootElement;
    Check(!hidden.TryGetProperty("title",out _) && !hidden.TryGetProperty("body",out _),"Hidden details excluded from transport");
    Check(!store.Read(s=>s.HideDetails.Contains(owner)),"Default shows details");
    store.Change(s=>s.HideDetails.Add(owner));
    Check(Open().Read(s=>s.HideDetails.SetEquals([owner])),"Per-owner privacy persists independently");
    var keys = VapidHelper.GenerateVapidKeys();
    var device = new BrowserDevice(owner,"https://fcm.googleapis.com/send/test",keys.PublicKey,
        WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(16)));
    store.Change(s => {
        s.Devices.Add(device);
        s.Devices.Add(device with { Owner = Guid.NewGuid(), Endpoint = "https://web.push.apple.com/other" });
        s.Rules.Add(rule);
        return true;
    });
    var state = store.Read(s=>s);
    receipt=receipt with {Device=device};
    Check(!ReminderWorker.Due(notice.Slot,now.AddSeconds(-1)),"Not early");
    Check(ReminderWorker.Due(notice.Slot,now),"UK daylight time");
    Check(!ReminderWorker.Due(notice.Slot,now.AddMinutes(5)),"Expired");
    Check(!store.Change(s=>ReminderWorker.Claim(s,rule,receipt with {Device=state.Devices.Last()})),"Owner isolation");
    Check(store.Change(s=>ReminderWorker.Claim(s,rule,receipt)),"First delivery");
    store = Open();
    Check(!store.Change(s=>ReminderWorker.Claim(s,s.Rules.Single(),receipt)) && store.Read(s=>s.PrivateKey) == state.PrivateKey,"Durable dedup and VAPID identity");
    Check(store.Change(s=>ReminderWorker.Claim(s,s.Rules.Single(),receipt with {Slot=receipt.Slot.AddMinutes(1)})),"Other minute");
    Check(!System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(folder.GetFiles().Single().FullName)).Contains(device.Endpoint),"Protected file");
    store.Change(s=>{s.Rules.Add(muted);return true;});
    Check(!store.Change(s=>ReminderWorker.Claim(s,s.Rules[0],receipt with {Origin=muted.Date!.Value})),"Mute supersedes original claim");
    store.Change(s=>{s.Rules[1]=choices with { Date=day.AddDays(1) };return true;});
    Check(Open().Read(s=>s.Rules[1].Items!.SequenceEqual(choices.Items!)),"Selections survive restart");
    Check(ReminderWorker.Due(new(2026,3,29,1,30,0),DateTimeOffset.Parse("2026-03-29T01:00:00Z")),"Spring gap");
    Check(ReminderWorker.Due(new(2026,10,25,1,30,0),DateTimeOffset.Parse("2026-10-25T00:30:00Z")) &&
        !ReminderWorker.Due(new(2026,10,25,1,30,0),DateTimeOffset.Parse("2026-10-25T01:30:00Z")),"Autumn repeat");
    Check(RemindersController.Allowed(device.Endpoint) && !RemindersController.Allowed("https://localhost/test") &&
          !RemindersController.Allowed("https://fcm.googleapis.com.example.org/test"),"Push endpoint constraints");
    var handler = new LocalPush();
    using var http = new HttpClient(handler);
    var sender = new ReminderSender(store,http);
    Check(!await sender.TestAsync(device with {Owner=Guid.NewGuid()},default) && !handler.Valid,"Reject another account's device");
    Check(await sender.TestAsync(device,default) && handler.Valid,"Test notification uses encrypted transport");
    Check(await sender.SendAsync(device,"synthetic notification",default) && handler.Valid,"Repeated use of push client");
    using var client = new WebPushClient(http);
    client.SetVapidDetails(new VapidDetails(store.Subject,state.PublicKey,state.PrivateKey));
    await client.SendNotificationAsync(new PushSubscription(device.Endpoint,device.P256dh,device.Auth),
        "synthetic notification",new Dictionary<string,object>{{"TTL",300}},CancellationToken.None);
    Check(handler.Valid,"Encrypted Web Push with VAPID and short TTL");
    settings["PlannerDemo:Enabled"]="true";
    Check(!Open().Enabled,"Demo isolation");
    Console.WriteLine($"{count} reminder checks passed without network access.");
}
finally { folder.Delete(true); }

sealed class LocalPush : HttpMessageHandler
{
    public bool Valid;
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request,CancellationToken token)
    {
        Valid = request.Headers.GetValues("TTL").Single()=="300" && request.Headers.Contains("Authorization") &&
            request.Content != null && !(await request.Content.ReadAsStringAsync(token)).Contains("synthetic notification");
        return new HttpResponseMessage(System.Net.HttpStatusCode.Created);
    }
}

sealed class TestHost : IHostEnvironment
{
    public string EnvironmentName { get; set; } = Environments.Development;
    public string ApplicationName { get; set; } = "Tests";
    public string ContentRootPath { get; set; } = "";
    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
}
