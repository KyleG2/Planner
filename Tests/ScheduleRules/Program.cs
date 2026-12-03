// Tests/ScheduleRules/Program.cs
// Database-free calendar classification and edit-validation checks using a fixed clock and fake
// repository.

using Planner.Business.Services;
using Planner.Business.Models.Schedule;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Schedule;

var checks = 0;
// Fails the harness immediately when the stated invariant is false.
void Check(bool condition, string message) { if (!condition) throw new Exception(message); checks++; }
var settings = new PlannerSettingsData(true, "england-and-wales", 15, new byte[8], DateTime.UtcNow, 2030);
var monday = new DateOnly(2026, 9, 14);
Check(ScheduleRules.DayBit(monday) == 1 && ScheduleRules.DayBit(monday.AddDays(6)) == 64, "Weekday bit order");
Check(ScheduleRules.MaxDate(new DateOnly(2026, 2, 15)) == new DateOnly(2028, 2, 29), "Leap-year horizon");
Check(ScheduleRules.MaxDate(new DateOnly(2026, 12, 31)) == new DateOnly(2028, 12, 31), "Year-end horizon");
Check(ScheduleRules.Classify(monday, settings, null, false) == (false, true), "Weekly work pattern");
Check(ScheduleRules.Classify(monday, settings, null, true) == (true, false), "Bank holiday beats weekly work");
Check(ScheduleRules.Classify(monday, settings, new(monday, false, true), true) == (true, false), "Bank holiday beats explicit work");
Check(ScheduleRules.Classify(monday, settings with { BankHolidaysAreDaysOff = false }, new(monday, true, null), true) == (true, false), "Manual holiday survives bank toggle");
Check(ScheduleRules.Classify(monday, settings with { BankHolidaysAreDaysOff = false }, null, true) == (false, true), "Disabled bank holidays restore weekly work");
Check(ScheduleRules.Classify(monday, settings, new(monday, false, false), false) == (false, false), "Explicit non-workday");
Check(ScheduleRules.Classify(monday.AddDays(5), settings, new(monday.AddDays(5), false, true), false) == (false, true), "Explicit weekend work");
// A concrete week: work Mon/Tue/Thu, holiday Wed/Sat, neither Fri/Sun.
// Expected date sets are stated independently of the matching implementation.
var cases = new (string? Kind, byte? Mask, string? Mode, int[] Days)[]
{
    ("W", null, null, [0, 1, 3]), ("H", null, null, [2, 5]),
    (null, 65, null, [0, 6]), (null, 127, null, [0, 1, 2, 3, 4, 5, 6]),
    ("W", 41, "O", [0, 3]), ("W", 41, "A", [0, 1, 3, 5]),
    ("H", 41, "O", [5]), ("H", 41, "A", [0, 2, 3, 5]),
    ("W", 64, "O", []), ("W", 64, "A", [0, 1, 3, 6]),
    ("H", 2, "O", []), ("H", 2, "A", [1, 2, 5]),
    (null, null, null, []) // A manual-only routine has no automatic dates.
};
foreach (var example in cases)
{
    var routine = new ScheduledRoutineData(1, "Test", "Regular", DateTime.UtcNow, null, example.Kind, example.Mask, example.Mode, 0);
    var actual = Enumerable.Range(0, 7).Where(i => ScheduleRules.Matches(routine, monday.AddDays(i), i is 2 or 5, i is 0 or 1 or 3));
    Check(actual.SequenceEqual(example.Days), $"Calendar scenario {example.Kind}/{example.Mask}/{example.Mode}");
}
var clock = new FixedClock(new DateTimeOffset(2026, 9, 13, 23, 30, 0, TimeSpan.Zero));
var repo = new FakeRepository(settings);
var service = new ScheduleService(repo, clock);
Check(service.Today == monday, "UK local date crosses midnight during BST");
var view = await service.GetAsync(2026, 9);
Check(view.Days.Count == 42 && view.Days[0].Date.DayOfWeek == DayOfWeek.Monday, "Monday-first month grid");
Check(view.Days.Single(d => d.Date == monday).Routines.Select(r => r.Id).SequenceEqual(new[] { 2 }), "Manual include and exclusion override recurrence");
Check(view.Days.Single(d => d.Date == monday).ExcludedRoutines.Single().Id == 1, "Excluded routine can be restored");
await service.EditAsync(new ScheduleEdit { Action = "Days", Kind = "H", ExpectedVersion = new byte[8], Ranges = [new(monday, monday.AddDays(2)), new(monday.AddDays(1), monday.AddDays(3))] });
Check(repo.LastEdit!.Dates.Count == 4, "Overlapping inclusive holiday ranges deduplicated");
// Checks that the supplied invalid operation is rejected rather than silently accepted.
async Task Reject(ScheduleEdit edit)
{
    try { await service.EditAsync(edit); throw new Exception("Invalid edit was accepted"); }
    catch (ArgumentException) { checks++; }
}
await Reject(new() { Action = "Days", Kind = "H", ExpectedVersion = new byte[8], Dates = [new(monday.AddDays(-1), true)] });
await Reject(new() { Action = "Days", Kind = "H", ExpectedVersion = new byte[8], Ranges = [new(monday.AddDays(1), monday)] });
await Reject(new() { Action = "Days", Kind = "H", ExpectedVersion = new byte[8], Dates = [new(ScheduleRules.MaxDate(monday).AddDays(1), true)] });
await Reject(new() { Action = "Rule", RoutineId = 1, ExpectedVersion = new byte[8] });
await Reject(new() { Action = "Rule", RoutineId = 1, Kind = "W", WeekdayMask = 1, ExpectedVersion = new byte[8] });
await Reject(new() { Action = "Rule", RoutineId = 1, Kind = "W", WeekdayMode = "O", ExpectedVersion = new byte[8] });
await Reject(new() { Action = "Days", Kind = "H", ExpectedVersion = new byte[8], Dates = null });
// Interval rules use the same anchor arithmetic for every reusable source.
var anchor = new DateOnly(2026, 1, 31);
Check(ScheduleRules.IntervalMatches(anchor, anchor, 2, "D"), "Interval includes its anchor");
Check(ScheduleRules.IntervalMatches(anchor.AddDays(4), anchor, 2, "D") && !ScheduleRules.IntervalMatches(anchor.AddDays(3), anchor, 2, "D"), "Every two days");
Check(ScheduleRules.IntervalMatches(anchor.AddDays(14), anchor, 2, "W") && !ScheduleRules.IntervalMatches(anchor.AddDays(7), anchor, 2, "W"), "Every two weeks");
Check(ScheduleRules.IntervalMatches(new(2026,2,28), anchor, 1, "M") && ScheduleRules.IntervalMatches(new(2026,3,31), anchor, 1, "M") && !ScheduleRules.IntervalMatches(new(2026,3,28), anchor, 1, "M"), "Month-end anchor does not drift");
Check(ScheduleRules.IntervalMatches(new(2025,2,28), new(2024,2,29), 1, "Y") && ScheduleRules.IntervalMatches(new(2028,2,29),new(2024,2,29),1,"Y"), "Leap-day yearly repeats");
Check(!ScheduleRules.IntervalMatches(anchor.AddDays(-1),anchor,1,"D") && !ScheduleRules.IntervalMatches(anchor,anchor,0,"D"), "No dates before anchor or invalid interval");
var intervalRoutine = new ScheduledRoutineData(3,"Monthly","Regular",DateTime.UtcNow,null,null,null,null,0,IntervalEvery:1,IntervalUnit:"M",IntervalStartDate:anchor);
Check(ScheduleRules.Matches(intervalRoutine,new(2026,2,28),false,false), "Routine uses interval with no weekday or day category");
await service.EditAsync(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=2,IntervalUnit="W",IntervalStartDate=monday });
Check(repo.LastEdit!.IntervalEvery==2 && repo.LastEdit.IntervalUnit=="W" && repo.LastEdit.IntervalStartDate==monday && repo.LastEdit.WeekdayMask is null, "Interval survives service-to-repository contract");
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=0,IntervalUnit="D",IntervalStartDate=monday });
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=1000,IntervalUnit="D",IntervalStartDate=monday });
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=1,IntervalUnit="Q",IntervalStartDate=monday });
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=1,IntervalUnit="D" });
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=1,IntervalUnit="D",IntervalStartDate=monday,WeekdayMask=1 });
await Reject(new() { Action="Rule",RoutineId=1,ExpectedVersion=new byte[8],IntervalEvery=1,IntervalUnit="D",IntervalStartDate=monday.AddDays(-1) });
await Reject(new() { Action="Days",ExpectedVersion=new byte[8],IntervalEvery=1 });
var template = new Planner.DataAccess.Contracts.Habits.HabitBook { Month=null,Records=[new(){Date=new(2000,1,1)}] };
var emptyBook = new Planner.DataAccess.Contracts.Habits.HabitBook { Month=new(2001,1,1) };
var loggedBook = new Planner.DataAccess.Contracts.Habits.HabitBook { Month=new(2026,9,1),Records=[new(){Date=monday,Value="08:00"},new(){Date=monday.AddDays(-2),Value=null}] };
Check(HabitService.FirstLoggedDate([template,emptyBook]) is null,"Templates and empty layouts do not extend tracking history");
Check(HabitService.FirstLoggedDate([template,emptyBook,loggedBook])==monday.AddDays(-2),"First persisted log bounds history, including cleared records");
Check(HabitService.ClampMonth(new(2000,1,1),[template,emptyBook,loggedBook],monday)==new DateOnly(2026,9,1),"Old month URL resolves to first logged month");
Check(HabitService.ClampMonth(new(2000,1,1),[template,emptyBook],monday)==new DateOnly(2026,9,1),"New account starts in current month");
Check(HabitService.ClampMonth(new(2026,11,1),[loggedBook],monday)==new DateOnly(2026,11,1),"Future setup remains reachable");
// Setup sources are read-only and earlier than the target; archived templates are retained.
var setupTarget = new DateOnly(2026,11,1);
var setupNumber = Guid.NewGuid();var setupSuccess=Guid.NewGuid();
var setupSource = new Planner.DataAccess.Contracts.Habits.HabitBook {Id=Guid.NewGuid(),Month=new(2026,10,1),Version=Convert.ToBase64String(new byte[8]),
 Definitions=[new(){Id=setupNumber,Title="Pages",Kind="number"},new(){Id=setupSuccess,Title="Read",Kind="success",Dependencies=[new("number",HabitId:setupNumber,Comparison:"over",Threshold:"5")]}],
 Records=[new(){HabitId=setupNumber,Date=new(2026,10,15),Value="8"}]};
var setupLegacy = new Planner.DataAccess.Contracts.Habits.HabitBook {Id=Guid.NewGuid(),Month=null,Title="Retained",Version=setupSource.Version,Definitions=setupSource.Definitions};
var setupFuture = new Planner.DataAccess.Contracts.Habits.HabitBook {Id=Guid.NewGuid(),Month=new(2026,12,1),Definitions=setupSource.Definitions};
var setupBooks=new[]{setupSource,setupLegacy,setupFuture,new Planner.DataAccess.Contracts.Habits.HabitBook{Id=Guid.NewGuid(),Month=new(2026,9,1)}};
Check(HabitService.EligibleSetupMonths(setupBooks,setupTarget).Select(b=>b.Id).SequenceEqual(new[]{setupSource.Id}),"Only previous habit-bearing months are eligible");
var setupInput=new Planner.DataAccess.Contracts.Habits.SaveHabitBook(Guid.NewGuid(),setupTarget,"Tracker","Europe/London",null,[],null,setupSource.Id,setupSource.Version);
var copiedSetup=HabitService.CopySetup(setupInput,setupBooks);
Check(copiedSetup.Count==2&&copiedSetup.All(h=>h.Id!=setupNumber&&h.Id!=setupSuccess),"Copied habits have independent identities");
Check(copiedSetup[1].Dependencies[0].HabitId==copiedSetup[0].Id,"Copied conditions refer to the copied habit");
Check(setupSource.Records.Single().Value=="8"&&setupSource.Definitions[0].Id==setupNumber,"Copy never changes source definitions or daily results");
void RejectSetup(Planner.DataAccess.Contracts.Habits.SaveHabitBook input,IEnumerable<Planner.DataAccess.Contracts.Habits.HabitBook> books){
 try{HabitService.CopySetup(input,books);}catch(Exception e)when(e is ArgumentException or Planner.DataAccess.Exceptions.PlannerDataException){checks++;return;}throw new Exception("Invalid setup copy accepted");
}
RejectSetup(setupInput with {ImportMonthId=setupFuture.Id},setupBooks);
RejectSetup(setupInput with {ImportSourceVersion=null},setupBooks);
RejectSetup(setupInput with {ImportSourceVersion="stale"},setupBooks);
RejectSetup(setupInput with {Definitions=copiedSetup},setupBooks);
RejectSetup(setupInput,setupBooks.Append(new(){Id=setupInput.Id,Month=setupTarget,Definitions=copiedSetup}));
RejectSetup(setupInput,[]);
Check(HabitService.CopySetup(setupInput with {ImportMonthId=null,ImportTemplateId=setupLegacy.Id},setupBooks).Count==2&&setupLegacy.Definitions.Count==2,"Legacy import retains the archived template");
Console.WriteLine($"Passed {checks} schedule rule and service checks.");

/// <summary>
/// Deterministic UTC clock used to test schedule boundaries without depending on the machine's
/// current time.
/// </summary>
sealed class FixedClock(DateTimeOffset now) : TimeProvider { 
/// <summary>
/// Returns the fixed test instant so date-boundary assertions remain deterministic.
/// </summary>
public override DateTimeOffset GetUtcNow() => now; }
/// <summary>
/// In-memory schedule fixture that supplies known settings and overrides for isolated business-rule
/// checks.
/// </summary>
sealed class FakeRepository(PlannerSettingsData settings) : IScheduleRepository
{
    public ScheduleEditData? LastEdit;
    /// <summary>
    /// Accepts a validated schedule edit in the fixture without accessing SQL Server.
    /// </summary>
    public Task EditAsync(ScheduleEditData edit, CancellationToken cancellationToken = default) { LastEdit = edit; return Task.CompletedTask; }
    /// <summary>
    /// Accepts a holiday import in the fixture without downloading or persisting a calendar.
    /// </summary>
    public Task ReplaceBankHolidaysAsync(IReadOnlyList<BankHolidayImportData> holidays, CancellationToken cancellationToken = default) => Task.CompletedTask;
    /// <summary>
    /// Returns the known calendar fixture used to test classifications and occurrence rules.
    /// </summary>
    public Task<ScheduleData> GetAsync(DateOnly start, DateOnly end, CancellationToken cancellationToken = default) => Task.FromResult(new ScheduleData(settings, [], [],
        [new(1, "Recurring", "Regular", DateTime.UtcNow, null, null, 1, null, 0), new(2, "One off", "Gym", DateTime.UtcNow, null, null, null, null, 1)],
        [new(1, new(2026, 9, 14), false), new(2, new(2026, 9, 14), true)]));
}
