// Tests/DayPlan/Program.cs
// Database-backed timing and daily-plan integration harness. Uses disposable fixtures to check
// nested references, spillover, completion and timing conflict handling.

using System.Text.Json;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Planner.Identity;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Infrastructure.Connections;
using Planner.DataAccess.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.Business.Models.Plans;
using Planner.Business.Models.Entries;
using Planner.Business.Models.Drafts;
using Planner.Business.Models.Schedule;
using Planner.Business.Services;
using Planner.DataAccess.Contracts.Workouts;
using Planner.DataAccess.Exceptions;

var count = 0;
// Fails the harness immediately when the stated invariant is false.
void Check(bool condition, string message) { if (!condition) throw new Exception(message); count++; }
var quick = new PlanNode { Title = "Quick routine", Start = 540, Children = [new() { Key="one", Title="First",Type="Step" },new() { Key="two",Title="Second",Type="Step" }] };
var quickLeaves = PlanTiming.Flatten(quick);
Check(quickLeaves.Count==2 && quickLeaves.All(l=>l.Minutes==540) && quickLeaves[1].ImmediatelyAfter,"Quick routines stay together without artificial minute gaps");
var mixed = new PlanNode { Start=540,Children=[new(){Key="a",Type="Step",Start=540},new(){Key="b",Type="Step"},new(){Key="c",Type="Step",Start=600}] };
Check(PlanTiming.Flatten(mixed).Single(l=>l.Path.EndsWith("/b")).Minutes is null,"Untimed children of mixed routines stay in Whenever");
var container = new PlanNode { Start=540,Children=[new(){Key="a",Type="Container",Start=540,Children=[new(){Key="b",Type="Step",Start=540},new(){Key="c",Title="Wrap up",Type="Step",Start=600}]},new(){Key="d",Title="Next step",Type="Step",Start=570}] };
Check(!PlanTiming.Align(container,false),"Later siblings must follow the last descendant");
PlanTiming.Align(container,true);
Check(container.Children[1].Start==600&&PlanTiming.Align(container,false),"Conflict repair moves the later sibling to the same minute");
PlanTiming.Shift(container.Children[0],60); Check(container.Children[0].Children[1].Start-container.Children[0].Children[0].Start==60,"Shifts preserve child spacing");
var nested = new PlanNode { Start=540,Children=[new(){Key="a",Type="Step"},new(){Key="b",Type="Container",Children=[new(){Key="c",Type="Step",Start=600}]}] };
Check(PlanTiming.Align(nested,false)&&nested.Children[0].Start==540,"A timed descendant also anchors the first child to its parent's start");
var nestedConflict = new PlanNode { Start=540,Children=[new(){Type="Container",Children=[new(){Type="Step",Start=480},new(){Type="Step",Start=600}]},new(){Type="Step",Start=550}] };
PlanTiming.Align(nestedConflict,true);
Check(PlanTiming.Align(nestedConflict,false)&&nestedConflict.Children[0].Start==540&&nestedConflict.Children[1].Start==PlanTiming.End(nestedConflict.Children[0]),"Nested repair preserves the parent anchor and permits a shared boundary minute");

DraftNode Step(string title, int start) => new() { Key = Guid.NewGuid().ToString(), Kind = "Step", Title = title, Start = start };
var workday = new StructuralDraft { Title = "Workday routine", Type = "Regular", Nodes =
[
    new() { Key = "morning", Kind = "Container", Title = "Morning", Start = 480, Children =
        [Step("Make bed", 480), Step("Shower", 485), Step("Tongue scrape", 500), Step("Brush teeth", 500),
         Step("Deodorant", 500), Step("Aftershave", 500), Step("Moisturise", 500), Step("Walk", 510),
         Step("Breakfast", 530), Step("Check phone", 560), Step("Start work", 570)] },
    new() { Key = "midday", Kind = "Container", Title = "Midday", Start = 570, Children =
        [Step("Work", 570), Step("Lunch", 780), Step("Work", 810), Step("Chores", 1020)] },
    new() { Key = "evening", Kind = "Container", Title = "Evening", Start = 1020, Children =
        [Step("Take down your laundry", 1270), Step("Duolingo", 1280), Step("Plan tomorrow", 1290),
         Step("Schedule prospects", 1290), Step("Track habits", 1290), Step("Put phone away", 1320),
         Step("Go to bed", 1320), Step("Read", 1320)] }
] };
StructuralDraftService.ValidateComplete(workday, "R");
var midday = workday.Nodes[1].Children;
workday.Nodes[2].Children.Insert(0, midday[^1]);
midday.RemoveAt(midday.Count - 1);
StructuralDraftService.ValidateComplete(workday, "R");
Check(workday.Nodes[2].Children.Select(step => step.Start).SequenceEqual(
    new int?[] { 1020, 1270, 1280, 1290, 1290, 1290, 1320, 1320, 1320 }), "Shared evening times stay in place");
workday.Nodes[2].Children[^1].Start = 1310;
try
{
    StructuralDraftService.ValidateComplete(workday, "R");
    throw new Exception("Draft publish accepted a backwards bedtime step");
}
catch (ArgumentException error)
{
    Check(error.Message.Contains("“Read” (21:50)") && error.Message.Contains("“Go to bed” (22:00)"),
        "Draft publish identifies the backwards step and the preceding step with their times");
}

// Source links use the owning routine and placement key, even when identical text appears
// repeatedly through different references. The occurrence path still identifies daily completion.
var linkedSteps = new List<PlanNode>
{
    new() { Key = "r10", Type = "Container", Title = "Preparation", Children =
    [
        new() { Key = "c20", Type = "Step", Title = "Check equipment" },
        new() { Key = "c21", Type = "Step", Title = "Check equipment" }
    ] }
};
var sources = new PlanNode { RoutineId = 7, Title = "Day", Children =
[
    new() { Key = "r1", Type = "Step", Title = "Check equipment" },
    new() { Key = "r2", RoutineId = 42, Title = "Morning", Children = linkedSteps },
    new() { Key = "r3", RoutineId = 42, Title = "Evening", Children = linkedSteps },
    new() { Key = "r4", RoutineId = 80, Children =
    [
        new() { Key = "r5", RoutineId = 99, Children =
        [
            new() { Key = "r88", Type = "Step", Title = "Check equipment" }
        ] }
    ] }
] };
var sourceLeaves = PlanTiming.Flatten(sources);
Check(sourceLeaves[0].SourceRoutineId == 7 && sourceLeaves[0].SourceKey == "r1",
    "An owned step links to its source routine and placement");
Check(sourceLeaves[1].SourceRoutineId == 42 && sourceLeaves[1].SourceKey == "c20"
    && sourceLeaves[2].SourceKey == "c21", "Duplicate text resolves to distinct container placements");
Check(sourceLeaves[1].Path != sourceLeaves[3].Path
    && sourceLeaves[1].SourceRoutineId == sourceLeaves[3].SourceRoutineId
    && sourceLeaves[1].SourceKey == sourceLeaves[3].SourceKey,
    "Repeated references retain separate occurrence paths and the same reusable source");
Check(sourceLeaves[^1].SourceRoutineId == 99 && sourceLeaves[^1].SourceKey == "r88",
    "A deeply referenced step links to its immediate owning routine");
if (args.Contains("--rules-only"))
{
    Console.WriteLine($"Passed {count} database-free timing and source-link checks.");
    return;
}

const string connection="Server=(localdb)\\PlannerEditorValidation;Database=PlannerAccountsTests;Integrated Security=True;Encrypt=True;TrustServerCertificate=True";
var services=new ServiceCollection();services.AddLogging();services.AddDbContext<PlannerIdentityDbContext>(o=>o.UseSqlServer(connection));services.AddIdentityCore<PlannerUser>().AddEntityFrameworkStores<PlannerIdentityDbContext>();
await using var provider=services.BuildServiceProvider(); var user=new PlannerUser{Id=Guid.NewGuid(),UserName="day-plan-"+Guid.NewGuid().ToString("N")[..8]};var password="DayPlan-only-"+Guid.NewGuid().ToString("N");
Check((await provider.GetRequiredService<UserManager<PlannerUser>>().CreateAsync(user,password)).Succeeded,"Disposable account created");
await using var sql=new SqlConnection(connection);await sql.OpenAsync();using(var command=sql.CreateCommand()){command.CommandText="EXEC PlanningInternal.ProvisionOwner @Owner,0";command.Parameters.AddWithValue("@Owner",user.Id);await command.ExecuteNonQueryAsync();}
var connections=new PlannerConnectionFactory(connection,new Owner(user.Id));var plans=new PlanRepository(connections);var routines=new RoutineRepository(connections);var repository=new PlannerEntryRepository(connections);var schedule=new ScheduleRepository(connections);
var trees=new PlanTreeService(plans,routines,repository);var entries=new PlannerEntryService(repository,TimeProvider.System,trees,plans);var days=new DayPlanService(plans,trees,schedule,repository,entries,TimeProvider.System);var calendar=new ScheduleService(schedule,TimeProvider.System,trees,plans);var today=days.Today;
// Creates disposable planning fixtures through the test connection and returns their generated
// identity.
async Task<int> Seed(string statement){await using var c=await connections.OpenConnectionAsync();using var cmd=c.CreateCommand();cmd.CommandText=statement;return Convert.ToInt32(await cmd.ExecuteScalarAsync());}
var routine=await Seed("DECLARE @Id INT,@Step INT,@Item INT; EXEC Planning.CreateRoutine N'Morning plan',N'Regular',@Id OUTPUT; EXEC Planning.CreateStep N'First task',1,@Id,NULL,@Step OUTPUT,@Item OUTPUT; EXEC Planning.CreateStep N'Second task',2,@Id,NULL,@Step OUTPUT,@Item OUTPUT; EXEC Planning.CreateStep N'Whenever task',3,@Id,NULL,@Step OUTPUT,@Item OUTPUT; SELECT @Id;");
// Builds and submits a timing edit using current source/timing versions and optional shift
// confirmation.
async Task<TimingResult> Edit(string kind,int id,string key,int? minutes,string action="SetTime",string? parent=null,int? index=null,bool confirm=false){var v=await trees.GetAsync(kind,id,default);return await trees.EditAsync(kind,id,new(){SourceVersion=v.SourceVersion,Version=v.Version,Key=key,Minutes=minutes,Action=action,Parent=parent,Index=index,ConfirmShifts=confirm},default);}
var v=await trees.GetAsync("R",routine,default);var first=v.Root.Children[0].Key;var second=v.Root.Children[1].Key;
Check((await Edit("R",routine,"root",540)).Saved,"Root time saved");
Check((await Edit("R",routine,second,600)).Saved,"Second time saved; first inherits root");
var conflict=await Edit("R",routine,second,null,"Move","root",0);
Check(conflict.RequiresTime&&!conflict.Saved&&conflict.Message!.Contains("First task")&&conflict.Message.Contains("Second task"),"Conflicting drag identifies both steps and asks for a new time without changing data");
v=await trees.GetAsync("R",routine,default);Check(v.Root.Children[0].Key==first,"Cancelled drag preserves order");
Check((await Edit("R",routine,second,540,"Move","root",0)).Saved,"Moving an item to a shared time saves without prompting");
v=await trees.GetAsync("R",routine,default);Check(v.Root.Children[0].Key==second&&v.Root.Children[1].Key==first&&v.Root.Children.Take(2).All(n=>n.Start==540),"Moved items preserve their equal times");
Check((await Edit("R",routine,first,1500)).Saved,"Overnight time saved");
var scheduleView=await calendar.GetAsync(today.Year,today.Month);await calendar.EditAsync(new(){Action="RoutineDates",ExpectedVersion=scheduleView.Settings.Version,RoutineId=routine,Dates=[new(today,true)]});
scheduleView=await calendar.GetAsync(today.Year,today.Month);Check(scheduleView.Days.Single(d=>d.Date==today.AddDays(1)).Routines.Any(r=>r.Id==routine&&r.OriginDate==today),"Calendar includes overnight continuation");
var day=await days.GetAsync(today,default);var later=await days.GetAsync(today.AddDays(1),default);
Check(day.Items.Any(i=>i.Id==routine&&i.Title=="Second task")&&!day.Items.Any(i=>i.Id==routine&&i.Title=="First task"),"Timed tasks appear only on their day");
var untimed=day.Items.Single(i=>i.Id==routine&&i.Title=="Whenever task");Check(later.Items.Any(i=>i.Key==untimed.Key),"Untimed tasks remain available on both days");
await days.CheckAsync(new(today,untimed.Key),default);later=await days.GetAsync(today.AddDays(1),default);Check(later.Items.Single(i=>i.Key==untimed.Key).IsCompleted,"Overnight occurrence shares completion state");
// Two references share live routine content, but have independent placement clocks and checkmarks.
var linked=await Seed("DECLARE @Id INT,@Step INT,@Item INT; EXEC Planning.CreateRoutine N'Linked preparation',N'Regular',@Id OUTPUT; EXEC Planning.CreateStep N'Prepare equipment',1,@Id,NULL,@Step OUTPUT,@Item OUTPUT; EXEC Planning.CreateStep N'Final check',2,@Id,NULL,@Step OUTPUT,@Item OUTPUT; SELECT @Id;");
await Edit("R",linked,"root",540); var linkedView=await trees.GetAsync("R",linked,default); await Edit("R",linked,linkedView.Root.Children[1].Key,600);
var parentRoutine=await Seed($"DECLARE @Id INT,@Item INT,@First INT,@Second INT; EXEC Planning.CreateRoutine N'Two preparations',N'Regular',@Id OUTPUT; EXEC Planning.CreateContainer N'Morning',1,@Id,NULL,@First OUTPUT,@Item OUTPUT; EXEC Planning.CreateContainer N'Afternoon',2,@Id,NULL,@Second OUTPUT,@Item OUTPUT; EXEC Planning.AddRoutineReference {linked},1,NULL,@First,@Item OUTPUT; EXEC Planning.AddRoutineReference {linked},1,NULL,@Second,@Item OUTPUT; SELECT @Id;");
var parentView=await trees.GetAsync("R",parentRoutine,default);
Check((await Edit("R",parentRoutine,parentView.Root.Children[1].Key,720)).Saved,"A routine reference has its own placement time");
parentView=await trees.GetAsync("R",parentRoutine,default);var linkedLeaves=PlanTiming.Flatten(parentView.Root);
Check(linkedLeaves.Select(l=>l.Path).Distinct().Count()==4&&linkedLeaves.Select(l=>l.Minutes).SequenceEqual(new int?[]{540,600,720,780}),"Repeated references retain independent paths and child spacing");
scheduleView=await calendar.GetAsync(today.Year,today.Month);await calendar.EditAsync(new(){Action="RoutineDates",ExpectedVersion=scheduleView.Settings.Version,RoutineId=parentRoutine,Dates=[new(today,true)]});
day=await days.GetAsync(today,default);var firstPlacement=day.Items.First(i=>i.Id==parentRoutine);await days.CheckAsync(new(today,firstPlacement.Key),default);
day=await days.GetAsync(today,default);Check(day.Items.Count(i=>i.Id==parentRoutine&&i.IsCompleted)==1,"Checking one reference's step does not check the other reference");
Check((await trees.GetAsync("R",linked,default)).Root.Start==540,"Placement timing never alters the source routine");
var routineService=new RoutineService(routines,new RoutineEditorRepository(connections),trees);
try { await routineService.ApplyEditAsync(parentRoutine,new("Reorder",parentView.SourceVersion,Order:parentView.Root.Children.AsEnumerable().Reverse().Select(n=>int.Parse(n.Key[1..])).ToArray()));throw new Exception("Legacy reorder bypassed timing conflicts"); }
catch(ArgumentException){count++;}
var context=await entries.ContextAsync(default);var itemA=Guid.NewGuid();var itemB=Guid.NewGuid();
var list=await entries.SaveAsync(null,new(){CreationToken=Guid.NewGuid(),CalendarVersion=context.CalendarVersion,Definition=new(){Type="O",Title="Evening checklist",Date=today,IsScheduled=true,Time="23:00",Items=[new(itemA,"Pack bag"),new(itemB,"Set alarm")]}},default);
Check((await Edit("E",list,"i"+itemB.ToString("D"),1500)).Saved,"To-do item times save");
try { await Edit("E",list,"root",1500); throw new Exception("A list root moved off its assigned date"); }
catch(ArgumentException){count++;}
day=await days.GetAsync(today,default);var a=day.Items.Single(i=>i.Id==list&&i.ItemId==itemA.ToString("D"));Check(a.Time=="23:00","First list item inherits list time");await days.CheckAsync(new(today,a.Key),default);
later=await days.GetAsync(today.AddDays(1),default);var b=later.Items.Single(i=>i.Id==list&&i.ItemId==itemB.ToString("D"));Check(b.ConfirmCompletion,"Last list item requires completion confirmation");await days.CheckAsync(new(today.AddDays(1),b.Key,true,true),default);
var completed=await entries.GetAsync(list,today,false,default);Check(completed.IsLocked&&completed.Items.All(i=>i.CompletedAtUtc.HasValue),"Completed occurrence is locked and retains completion ordering");
// Completed reusable occurrences retain their own definition and times.
context=await entries.ContextAsync(default);
var reused=await entries.SaveAsync(null,new(){CreationToken=Guid.NewGuid(),CalendarVersion=context.CalendarVersion,Definition=new(){Type="R",Title="Reusable evening",IsRecurring=true,IsScheduled=true,WeekdayMask=127,Time="23:00",Items=[new(itemA,"Original first"),new(itemB,"Original last")]}},default);
await Edit("E",reused,"i"+itemB.ToString("D"),1500);
var occurrence=await entries.GetAsync(reused,today,false,default);
await entries.ActionAsync(reused,new(){Action="Complete",ExpectedVersion=occurrence.Entry.Version,CalendarVersion=occurrence.Context.CalendarVersion,Date=today},default);
var template=await entries.GetAsync(reused,null,true,default);
await entries.SaveAsync(reused,new(){ExpectedVersion=template.Entry.Version,CalendarVersion=template.Context.CalendarVersion,Definition=new(){Type="R",Title="Changed future template",IsRecurring=true,IsScheduled=true,WeekdayMask=127,Time="08:00",Items=[new(itemA,"Changed first"),new(Guid.NewGuid(),"New future item")]}},default);
later=await days.GetAsync(today.AddDays(1),default);
Check(later.Items.Any(i=>i.Id==reused&&i.Origin==today&&i.Title=="Original last"&&i.Time=="01:00"&&i.IsCompleted),"Finished reusable occurrence keeps original items and overnight times");
Check(!later.Items.Any(i=>i.Id==reused&&i.Origin==today&&i.Title=="New future item"),"Template additions do not alter completed occurrences");
var entryCalendar=await entries.CalendarAsync(today.AddDays(1),today.AddDays(1),default);
Check(entryCalendar.Items.Any(i=>i.Id==reused&&i.OriginDate==today&&i.Title=="Reusable evening"),"Completed overnight occurrence keeps its calendar continuation");
var search=await entries.SearchAsync(null,null,false,today.AddDays(1),today.AddDays(1),1,"scheduledTodos",default);
Check(search.Items.Any(i=>i.Id==list),"Day managers find overnight lists that originated yesterday");
v=await trees.GetAsync("R",routine,default);
try { await trees.EditAsync("R",routine,new(){SourceVersion="stale",Key="root",Action="SetTime",Minutes=500},default); throw new Exception("Stale timing accepted"); }
catch(PlannerDataException e) when(e.Error==PlannerDataError.StaleState){count++;}
// A gym placement resumes the current day's workout, including across tabs.
var gym=await Seed("DECLARE @Id INT; EXEC Planning.CreateRoutine N'Day plan workout',N'Gym',@Id OUTPUT; SELECT @Id;");
scheduleView=await calendar.GetAsync(today.Year,today.Month);await calendar.EditAsync(new(){Action="RoutineDates",ExpectedVersion=scheduleView.Settings.Version,RoutineId=gym,Dates=[new(today,true)]});
day=await days.GetAsync(today,default);var gymCard=day.Items.Single(i=>i.Id==gym&&i.Kind=="R");
Check(gymCard.Type=="Workout"&&!gymCard.CanCheck,"Gym routines become one workout card rather than checkboxes");
var workoutId=await days.OpenWorkoutAsync(new(today,gymCard.Key),default);
Check(await days.OpenWorkoutAsync(new(today,gymCard.Key),default)==workoutId,"Opening a workout twice resumes the same session");
var workoutRepo=new WorkoutRepository(connections);var workout=await workoutRepo.GetAsync(workoutId);
await workoutRepo.SaveAsync(workoutId,new(Convert.FromBase64String(workout.Header.Version),workout.Header.Title,gym,DateTime.UtcNow.AddMinutes(-20),DateTime.UtcNow.AddMinutes(-10),true,[]));
day=await days.GetAsync(today,default);var finished=day.Items.Single(i=>i.Key==gymCard.Key);
Check(finished.IsCompleted&&finished.CompletedAtUtc>DateTime.UtcNow.AddMinutes(-2),"Finish workout completes Day Plan in click order, independently of entered finish time");
Check(await days.OpenWorkoutAsync(new(today,gymCard.Key),default)==workoutId,"Completed workouts reopen without creating a duplicate");
var exercise=await workoutRepo.CreateExerciseAsync("Progress check");
for(var n=0;n<12;n++){
    var created=await workoutRepo.CreateAsync(Guid.NewGuid(),"Europe/London",today,null,null);
    var session=await workoutRepo.GetAsync(created.Id);
    await workoutRepo.SaveAsync(created.Id,new(Convert.FromBase64String(session.Header.Version),"History "+n,null,DateTime.UtcNow.AddMinutes(-20),DateTime.UtcNow,true,[new(Guid.NewGuid(),exercise,"Progress check",1,1,false,[new(1,8,n)])]));
}
var history=await workoutRepo.HistoryAsync([exercise],null,null);
Check(history.PageNumber==1&&history.TotalPages==2&&history.Workouts[0].Workout.Title=="History 11", "History starts on the newest page");
Check(history.Workouts.Zip(history.Workouts.Skip(1)).All(p=>p.First.Workout.CreatedOnUtc>=p.Second.Workout.CreatedOnUtc),"All progress rows are newest first");
var other=new PlanRepository(new PlannerConnectionFactory(connection,new Owner(Guid.NewGuid())));Check((await other.GetAsync()).Timings.Count==0&&(await other.GetAsync()).Completions.Count==0,"Timing and completion records are owner isolated");
// A few extra synthetic entries make the phone/desktop preview cover all card types.
foreach (var definition in new EntryDefinition[] {
    new(){Type="S",Title="Collect parcel",Date=today,IsScheduled=true},
    new(){Type="T",Title="Stretch and walk",IsRecurring=true,IsScheduled=true,WeekdayMask=127,Time="11:00"},
    new(){Type="A",Title="Meet Alex",Date=today,IsScheduled=true,Time="14:00",EndTime="15:00",Location="Cafe"}
}) { context=await entries.ContextAsync(default);await entries.SaveAsync(null,new(){CreationToken=Guid.NewGuid(),CalendarVersion=context.CalendarVersion,Definition=definition},default); }
// Exercise the same occurrence and series commands used by the three schedule managers.
if (args.Contains("--manager-checks"))
{
    var features = new PlanFeatureService(plans,repository,TimeProvider.System);
    async Task Assign(string kind,int id,AssignmentSchedule assignment)
    {
        var snap = await features.AssignmentAsync(kind,id,default);
        await features.SaveAssignmentAsync(new(kind,id,snap.GetProperty("version").GetString()!,
            snap.GetProperty("calendarVersion").GetString()!,assignment),default);
    }
    var tomorrow = today.AddDays(1);
    var effectiveDay = today.AddDays(2);
    var permanent = await entries.SaveAsync(null,new() { CreationToken=Guid.NewGuid(),
        CalendarVersion=(await entries.ContextAsync(default)).CalendarVersion,
        Definition=new(){ Type="P", Title="Weekly library list" } },default);
    foreach (var (kind,id) in new[] { ("R",routine),("E",permanent) })
    {
        await Assign(kind,id,new(){ Repeat=true,WeekdayMask=127,Time="10:00" });
        await Assign(kind,id,new(){ OnlyOccurrence=tomorrow,Dates=[new(tomorrow,true,"11:00",true)] });
        var snap = await features.AssignmentAsync(kind,id,default);
        Check(snap.GetProperty("schedule").GetProperty("dates").EnumerateArray().Any(d=>
            d.GetProperty("date").GetDateTime().Date==tomorrow.ToDateTime(TimeOnly.MinValue) &&
            d.GetProperty("time").GetString()=="11:00"),"One occurrence clock stored for "+kind);
        await Assign(kind,id,new(){ EffectiveFrom=effectiveDay,Repeat=true,WeekdayMask=127,Time="12:00" });
    }
    var links = (await plans.GetAsync(default)).PermanentDates!.Where(l=>l.EntryId==permanent).ToList();
    Check(links.Single(l=>l.Date==today).Time=="10:00" && links.Single(l=>l.Date==tomorrow).Time=="11:00" &&
        links.Single(l=>l.Date==effectiveDay).Time=="12:00","Permanent list retains previous days and dated clocks");
    var meeting = new EntryDefinition{ Type="A",Title="Meeting",Time="08:00",EndTime="09:00",IsRecurring=true,IsScheduled=true,WeekdayMask=127 };
    var meetingId = await entries.SaveAsync(null,new(){CreationToken=Guid.NewGuid(),CalendarVersion=(await entries.ContextAsync(default)).CalendarVersion,Definition=meeting},default);
    var savedMeeting = await entries.GetAsync(meetingId,null,false,default);
    meeting.EffectiveFrom=effectiveDay;
    meeting.Time="14:00";
    meeting.EndTime="15:00";
    await entries.SaveAsync(meetingId,new(){ExpectedVersion=savedMeeting.Entry.Version,CalendarVersion=savedMeeting.Context.CalendarVersion,Definition=meeting},default);
    savedMeeting=await entries.GetAsync(meetingId,null,false,default);
    var moved=await features.TransferAsync(new(meetingId,tomorrow,tomorrow,"Move",savedMeeting.Entry.Version,savedMeeting.Context.CalendarVersion,Guid.NewGuid(),"10:30","11:30"),default);
    Check(moved.GetProperty("id").GetInt32()==meetingId,"Clock edit preserves reminder identity");
    var projected=(await entries.CalendarAsync(today,effectiveDay,default)).Items.Where(i=>i.Id==meetingId).OrderBy(i=>i.Date).ToArray();
    Check(projected.Select(i=>i.Time?[..5]).SequenceEqual(new[]{"08:00","10:30","14:00"}) &&
        projected.Select(i=>i.EndTime?[..5]).SequenceEqual(new[]{"09:00","11:30","15:00"}),"Both appointment clocks follow scope");
    savedMeeting=await entries.GetAsync(meetingId,null,false,default);
    await entries.ActionAsync(meetingId,new(){Action="HideOccurrence",Date=today,ExpectedVersion=savedMeeting.Entry.Version,CalendarVersion=savedMeeting.Context.CalendarVersion},default);
    Check(!(await days.BuildAsync(today,default)).Items.Any(i=>i.Kind=="E" && i.Id==meetingId),"Hidden date omitted from reminder projection");
    Console.WriteLine($"PASS: {count} checks including schedule management.");
    return;
}
var directory=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,"../../../../../Tests/artifacts"));Directory.CreateDirectory(directory);await File.WriteAllTextAsync(Path.Combine(directory,"day-plan-fixture.json"),JsonSerializer.Serialize(new{username=user.UserName,password,routine,list,today}));
Console.WriteLine($"PASS: {count} timing, conflict, overnight, completion, calendar and owner-isolation checks. Disposable browser fixture prepared.");
/// <summary>
/// Fixed account context used by the integration harness to exercise SQL ownership isolation.
/// </summary>
sealed record Owner(Guid Id):IPlannerOwner;
