// Tests/EntryRules/Program.cs
// Database-free console assertions for entry validation, recurrence, completion cutoffs and London
// time boundaries.

using Planner.Business.Services;
using Planner.Business.Models.Entries;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Schedule;

var checks = 0;
// Fails the harness immediately when the stated invariant is false.
void Check(bool value, string message) { if (!value) throw new Exception(message); checks++; }
var monday = new DateOnly(2026, 9, 14);
var settings = new PlannerSettingsData(true, "england-and-wales", 15, new byte[8], null, null);
var data = new PlannerEntrySnapshot(settings, [new(monday.AddDays(2), true, null), new(monday.AddDays(5), false, true)], [new(monday, "Bank holiday")], []);
var now = new DateTimeOffset(2026, 9, 16, 11, 0, 0, TimeSpan.Zero);
var rules = new EntryRules(data, now);
var entry = new PlannerEntryData { Type = "R", Title = "List", CreatedDate = monday, IsRecurring = true, IsScheduled = true };
var cases = new (string? Kind, byte? Mask, string? Mode, int[] Matches)[] {
    ("W", null, null, [1,3,5]), ("H", null, null, [0,2]), (null,65,null,[0,6]),
    ("W",41,"O",[3,5]), ("W",41,"A",[0,1,3,5]), ("H",41,"O",[0]), ("H",41,"A",[0,2,3,5])
};
foreach (var sample in cases) {
    entry.DayKind=sample.Kind; entry.WeekdayMask=sample.Mask; entry.WeekdayMode=sample.Mode;
    Check(Enumerable.Range(0,7).Where(i=>rules.Occurs(entry,monday.AddDays(i))).SequenceEqual(sample.Matches), $"Recurrence {sample}");
}
entry.DayKind=null; entry.WeekdayMode=null; entry.WeekdayMask=127;
entry.Dates=[new(monday.AddDays(2),false)];
Check(!rules.Occurs(entry,monday.AddDays(2)),"Manual exclusion");
Check(rules.Latest(entry)==monday.AddDays(1),"Latest respects excluded today");
entry.WeekdayMask=null; entry.Dates=[new(monday.AddDays(5),true)];
Check(rules.Next(entry)==monday.AddDays(5),"Manual-only next date");
entry.Dates=[];entry.WeekdayMask=127;
Check(!rules.Active(entry,monday.AddDays(1)) && rules.Active(entry,monday.AddDays(2)),"Superseded list locks");
entry.CompletedThroughDate=monday.AddDays(4);
Check(!rules.Active(entry,monday.AddDays(3)) && rules.Active(entry,monday.AddDays(5)),"Future completion cutoff");
entry.Type="T";entry.CompletedThroughDate=null;entry.Time="13:00";
Check(rules.Latest(entry)==monday.AddDays(1) && rules.Active(entry,monday.AddDays(1)),"Task remains active before today's time");
entry.Time="12:00";
Check(rules.Latest(entry)==monday.AddDays(2) && !rules.Active(entry,monday.AddDays(1)),"Task expires exactly at next start");
entry.SameTimeEveryDay=false;entry.Times=[new(2,"14:00",null)];
Check(rules.Latest(entry)==monday.AddDays(1),"Weekday task time");
entry.Type="A";entry.SameTimeEveryDay=true;entry.Time="11:00";entry.EndTime="12:00";
Check(!rules.Active(entry,monday.AddDays(2)),"Appointment inactive at end");
entry.Time="23:00";entry.EndTime="13:00";
Check(rules.Active(entry,monday.AddDays(1)),"Overnight appointment survives midnight");
entry.EndTime="12:00";
Check(!rules.Active(entry,monday.AddDays(1)),"Overnight appointment expires at end");
Check(EntryRules.ToUtc(new(2026,3,29),new(1,30))==new DateTime(2026,3,29,1,30,0,DateTimeKind.Utc),"Spring gap moves forward");
Check(EntryRules.ToUtc(new(2026,10,25),new(1,30))==new DateTime(2026,10,25,1,30,0,DateTimeKind.Utc),"Autumn ambiguity uses standard time");
entry.Type="P";entry.Items=[new(Guid.NewGuid(),"Done",1,true)];
Check(!rules.Active(entry,null) && !rules.Occurs(entry,monday.AddDays(2)),"Permanent complete, never scheduled");
entry.Items.Add(new(Guid.NewGuid(),"New",2,false));Check(rules.Active(entry,null),"Permanent reactivation");
entry.Type="R";entry.IsScheduled=false;entry.CompletedAtUtc=now.UtcDateTime;
Check(!rules.Active(entry,null) && rules.Next(entry)==null,"Unassigned completed reusable");
entry.CompletedAtUtc=null;Check(rules.Active(entry,null),"Unassigned reusable reset");
// Checks that the supplied invalid operation is rejected rather than silently accepted.
void Reject(EntryDefinition d) { try { PlannerEntryService.Validate(d,null,new(rules.Today,rules.MaxDate,Convert.ToBase64String(new byte[8]))); } catch(ArgumentException) { checks++;return; } throw new Exception("Invalid definition accepted"); }
Reject(new() {Type="T",Title="One-off task",IsRecurring=false});
Reject(new() {Type="A",Title="Missing end",Date=rules.Today,Time="12:00",IsScheduled=true});
Reject(new() {Type="R",Title="Missing rule",IsRecurring=true,IsScheduled=true});
Reject(new() {Type="P",Title="Permanent on calendar",IsScheduled=true});
Reject(new() {Type="S",Title="Past date",Date=rules.Today.AddDays(-1)});
Reject(new() {Type="S",Title="Beyond horizon",Date=rules.MaxDate.AddDays(1)});
var interval = new PlannerEntryData { Type="T",Title="Interval",CreatedDate=new(2024,1,1),IsRecurring=true,IsScheduled=true,IntervalEvery=2,IntervalUnit="D",IntervalStartDate=monday };
Check(rules.Occurs(interval,monday) && rules.Occurs(interval,monday.AddDays(2)) && !rules.Occurs(interval,monday.AddDays(1)) && !rules.Occurs(interval,monday.AddDays(-1)),"Every two days anchored at start");
interval.IntervalUnit="W";
Check(rules.Occurs(interval,monday.AddDays(14)) && !rules.Occurs(interval,monday.AddDays(7)),"Every two weeks");
interval.IntervalUnit="M";interval.IntervalEvery=1;interval.IntervalStartDate=new(2026,1,31);
Check(rules.Occurs(interval,new(2026,2,28)) && rules.Occurs(interval,new(2026,3,31)) && !rules.Occurs(interval,new(2026,3,28)),"Monthly repeats retain day-31 anchor");
interval.IntervalUnit="Y";interval.IntervalStartDate=new(2024,2,29);
Check(rules.Occurs(interval,new(2025,2,28)) && !rules.Occurs(interval,new(2025,3,1)),"Leap-day yearly repeats");
interval.Type="R";interval.CompletedThroughDate=new(2025,2,28);interval.CompletedSnapshot="{}";interval.Dates=[new(new(2025,2,28),false)];
Check(!rules.Occurs(interval,new(2025,2,28)),"Explicit hide overrides frozen completed occurrence");
var allDay = new PlannerEntryData {Type="A",Title="Day off",CreatedDate=monday,Date=rules.Today,IsScheduled=true,IsAllDay=true};
Check(rules.Active(allDay,rules.Today),"All-day event stays active during its day");
Check(!new EntryRules(data,new DateTimeOffset(2026,9,16,23,0,0,TimeSpan.Zero)).Active(allDay,rules.Today),"All-day event expires at local midnight");
var context = new EntryContext(rules.Today,rules.MaxDate,Convert.ToBase64String(new byte[8]));
PlannerEntryService.Validate(new(){Type="A",Title="All day",Date=rules.Today,IsScheduled=true,IsAllDay=true},null,context);checks++;
PlannerEntryService.Validate(new(){Type="R",Title="Weekday times",IsRecurring=true,IsScheduled=true,WeekdayMask=127,SameTimeEveryDay=false,Times=Enumerable.Range(0,7).Select(i=>new EntryTimeData(i,"09:00",null)).ToList()},null,context);checks++;
Reject(new(){Type="T",Title="Bad all day",IsRecurring=true,IsAllDay=true});
Reject(new(){Type="T",Title="Conflicting rules",IsRecurring=true,IsScheduled=true,IntervalEvery=1,IntervalUnit="D",IntervalStartDate=rules.Today,WeekdayMask=1});
Reject(new(){Type="R",Title="Partial interval",IsRecurring=true,IntervalEvery=1});
Reject(new(){Type="T",Title="Zero interval",IsRecurring=true,IntervalEvery=0,IntervalUnit="D",IntervalStartDate=rules.Today});
Reject(new(){Type="A",Title="All day with times",Date=rules.Today,IsAllDay=true,Time="09:00",EndTime="10:00"});
PlannerEntryService.Validate(new(){Type="A",Title="Interval appointment",IsRecurring=true,IsScheduled=true,IntervalEvery=2,IntervalUnit="W",IntervalStartDate=rules.Today,Time="09:00",EndTime="10:00"},null,context);checks++;
PlannerEntryService.Validate(new(){Type="A",Title="Interval all-day event",IsRecurring=true,IsScheduled=true,IntervalEvery=1,IntervalUnit="Y",IntervalStartDate=rules.Today,IsAllDay=true},null,context);checks++;
interval.Type="A";interval.CompletedSnapshot=null;interval.CompletedThroughDate=null;interval.Dates=[];
Check(rules.Occurs(interval,new(2025,2,28)) && !rules.Occurs(interval,new(2025,3,1)),"Appointments use the shared interval anchor rules");
// Day managers must discover an exclusion even though neither occurrence expansion nor
// date-filtered search returns the hidden item. Completed/past exclusions remain read only.
var projectionData = data with { Entries = [
    new() { Id=1, Type="T", Title="Hidden task", Version="task-version", CreatedDate=monday, IsRecurring=true,
        IsScheduled=true, WeekdayMask=127, Dates=[new(rules.Today,false),new(rules.Today.AddDays(1),true),new(rules.Today.AddDays(3),false)] },
    new() { Id=2, Type="A", Title="Hidden event", Version="event-version", CreatedDate=monday, IsRecurring=true,
        IsScheduled=true, WeekdayMask=127, Time="09:00", EndTime="10:00", Dates=[new(rules.Today,false)] },
    new() { Id=3, Type="R", Title="Completed list", Version="list-version", CreatedDate=monday, IsRecurring=true,
        IsScheduled=true, WeekdayMask=127, CompletedThroughDate=rules.Today, Dates=[new(rules.Today,false)] },
    new() { Id=4, Type="R", Title="Not scheduled", CreatedDate=monday, IsRecurring=true, IsScheduled=false, Dates=[new(rules.Today,false)] },
    new() { Id=5, Type="S", Title="Not recurring", CreatedDate=monday, IsScheduled=true, Date=rules.Today, Dates=[new(rules.Today,false)] }
] };
var projection = new PlannerEntryService(new ProjectionRepository(projectionData), new ProjectionClock(now));
var projected = await projection.CalendarAsync(rules.Today,rules.Today.AddDays(1),default);
Check(projected.HiddenItems?.Count==3,"Hidden metadata excludes unscheduled, non-recurring, included and out-of-range dates");
Check(!projected.Items.Any(e=>e.Date==rules.Today && e.Id is 1 or 2 or 3),"Hidden items do not leak into the visible calendar");
Check(projected.HiddenItems!.Where(e=>e.Id is 1 or 2).All(e=>e.CanRestore),"Current hidden task/event can restore the rule");
Check(!projected.HiddenItems!.Single(e=>e.Id==3).CanRestore,"Completed reusable occurrence remains read only");
Check(projected.HiddenItems!.Single(e=>e.Id==2) is {Date:var hiddenDate,Version:"event-version"} && hiddenDate==rules.Today,"Restore metadata carries exact origin date and concurrency version");
var historicalProjection = new PlannerEntryService(new ProjectionRepository(projectionData),new ProjectionClock(now.AddDays(1)));
Check((await historicalProjection.CalendarAsync(rules.Today,rules.Today,default)).HiddenItems!.All(e=>!e.CanRestore),"Past hidden occurrences remain discoverable and read only");
// Sort all matching definitions before paging; default ordering is unchanged.
var sortedSnapshot=data with {Entries=Enumerable.Range(1,14).Select(i=>new PlannerEntryData {Id=i,Type="P",Title=i%2==0?"Alpha":"Zulu",ModifiedOnUtc=new DateTime(2026,11,1),CreatedDate=monday}).ToArray()};
var sortedService=new PlannerEntryService(new ProjectionRepository(sortedSnapshot),new ProjectionClock(now));
var defaultSort=await sortedService.SearchAsync(null,null,false,null,null,1,"todos",default);
Check(defaultSort.Items.Select(i=>i.Id).SequenceEqual(Enumerable.Range(3,12).Reverse()),"Default modified order retains descending ID ties");
var nameSort=await sortedService.SearchAsync(null,null,false,null,null,1,"todos",default,"name");
Check(nameSort.Items.Take(6).Select(i=>i.Id).SequenceEqual(new[]{2,4,6,8,10,12}),"Name sorting has stable ascending identity ties");
var namePage=await sortedService.SearchAsync(null,null,false,null,null,2,"todos",default,"name");
Check(namePage.Items.Select(i=>i.Id).SequenceEqual(new[]{11,13}),"Selected sorting remains coherent across pages");
var reverseName=await sortedService.SearchAsync(null,null,false,null,null,1,"todos",default,"nameDesc");
Check(reverseName.Items.Take(6).All(i=>i.Title=="Zulu"),"Reverse-name sort uses the requested field");
Console.WriteLine($"{checks} entry rule checks passed.");

/// <summary>Read-only owner snapshot for calendar-projection tests; unexpected writes fail.</summary>
sealed class ProjectionRepository(PlannerEntrySnapshot snapshot) : Planner.DataAccess.Abstractions.Repositories.IPlannerEntryRepository
{
    /// <summary>Returns only the supplied account-owned snapshot.</summary>
    public Task<PlannerEntrySnapshot> GetAsync(int? id,CancellationToken token=default) => Task.FromResult(snapshot);
    /// <summary>Rejects definition writes from a calendar-read test.</summary>
    public Task<int> SaveAsync(int? id,Guid creationToken,byte[]? version,byte[] calendarVersion,EntryDefinition definition,CancellationToken token=default) => throw new InvalidOperationException("Unexpected save.");
    /// <summary>Rejects action writes from a calendar-read test.</summary>
    public Task ActionAsync(int id,EntryActionData action,CancellationToken token=default) => throw new InvalidOperationException("Unexpected action.");
}
/// <summary>Stable planning clock for current and historical projection boundaries.</summary>
sealed class ProjectionClock(DateTimeOffset now) : TimeProvider
{
    /// <summary>Returns the controlled UTC instant.</summary>
    public override DateTimeOffset GetUtcNow() => now;
}


