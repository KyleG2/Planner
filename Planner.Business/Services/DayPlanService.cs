// Planner.Business/Services/DayPlanService.cs
// Combines calendar rules, expanded timing trees, entry progress and workout logs for Plans/Day.
// Keeps origin dates and placement paths so identical-looking actions remain distinct.

using System.Text.Json;
using Planner.Business.Models.Plans;
using Planner.Business.Models.Entries;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Plans;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>
/// Combines scheduled routine leaves, dated entries and workout state into one actionable daily plan.
/// </summary>
public sealed class DayPlanService(IPlanRepository plans, PlanTreeService trees, IScheduleRepository schedule,
    IPlannerEntryRepository entryRepository, PlannerEntryService entries, TimeProvider clock)
{
    /// <summary>Gets the current planning date in Europe/London, including daylight-saving changes.</summary>
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(clock.GetUtcNow(), "Europe/London").DateTime);
    /// <summary>
    /// Expands scheduled sources into actionable leaves for the requested day, including spillover
    /// from earlier origin dates.
    /// </summary>
    /// <param name="input">The displayed date, or null to use today's London date.</param>
    /// <param name="token">Cancels snapshot reads and expansion of referenced routines.</param>
    /// <returns>Actions displayed on the date, retaining their source occurrence and placement identity.</returns>
    /// <exception cref="ArgumentException">The requested date falls outside the supported calendar.</exception>
    public async Task<DayPlanView> GetAsync(DateOnly? input, CancellationToken token)
    {
        var date = input ?? Today;
        if (date.Year < 1900 || date > ScheduleRules.MaxDate(Today)) throw new ArgumentException("Choose a date within the calendar limit.");
        if(date < Today)
        {
            var stored=await plans.FeatureAsync("History",new {date},token);
            if(stored.ValueKind==System.Text.Json.JsonValueKind.Null)
                return new(date,Today,ScheduleRules.MaxDate(Today),[],"Unavailable");
            var frozen=stored.Deserialize<DayPlanView>(new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
            var current=await plans.GetAsync(token);
            // Attendance is a dated outcome. Keep captured content immutable and
            // recheck membership and versions before enabling a correction.
            var attendance=date>=Today.AddDays(-5) && frozen.Items.Any(i=>i.Type=="Appointment / event")
                ? await entryRepository.GetAsync(null,token) : null;
            var rules=attendance is null?null:new EntryRules(attendance,clock.GetUtcNow());
            return frozen with {Today=Today,MaxDate=ScheduleRules.MaxDate(Today),HistoryStatus="Captured",
                Items=frozen.Items.Select(item=>{
                    var session=current.Sessions?.FirstOrDefault(s=>s.SessionKey==item.Key);
                    var progress=current.HistoricalProgress?.FirstOrDefault(p=>p.Kind==item.Kind&&p.Id==item.Id&&p.Origin==item.Origin&&p.Path==item.Path);
                    if(item.Kind=="E" && item.Type=="Appointment / event" && item.Origin>=Today.AddDays(-5) && item.Origin<=Today &&
                        attendance?.Entries.FirstOrDefault(e=>e.Id==item.Id && e.Type=="A") is {} entry && rules!.Occurs(entry,item.Origin))
                    {
                        var attended=entry.Outcomes.FirstOrDefault(o=>o.Date==item.Origin)?.IsFulfilled
                            ?? progress?.IsCompleted ?? item.IsCompleted;
                        return item with {CanCheck=true,IsLocked=false,Version=entry.Version,
                            CalendarVersion=Convert.ToBase64String(attendance.Settings.Version),IsCompleted=attended,
                            CompletedAtUtc=attended?progress?.CompletedAtUtc??item.CompletedAtUtc:null};
                    }
                    return item with {CanCheck=false,IsLocked=true,
                        IsCompleted=session?.IsFinalized??progress?.IsCompleted??item.IsCompleted,
                        CompletedAtUtc=session is not null?session.FinishedAtUtc:progress is not null?progress.CompletedAtUtc:item.CompletedAtUtc};
                }).ToArray(),Overdue=[]};
        }
        return await BuildAsync(date,token);
    }
    /// <summary>Projects a current/future day; historical consumers use GetAsync's captured content.</summary>
    public async Task<DayPlanView> BuildAsync(DateOnly date,CancellationToken token)
    {
        var state = await plans.GetAsync(token);
        var data = await schedule.GetAsync(date.AddDays(-30), date, token);
        var entryData = await entryRepository.GetAsync(null, token);
        var rules = new EntryRules(entryData, clock.GetUtcNow());
        var result = new List<DayPlanItem>();
        // One source can appear from several origin dates. Cache its expanded tree while keeping
        // each dated occurrence separate.
        var roots=new List<Planner.DataAccess.Contracts.Schedule.ScheduledRoutineData>();
        var cache = new Dictionary<(string, int), TimingView>();
        // Reuses each expanded source tree within this request so repeated dates do not trigger
        // duplicate expansion.
        async Task<TimingView> Tree(string kind, int id)
        {
            if (!cache.TryGetValue((kind, id), out var tree)) cache[(kind, id)] = tree = await trees.GetAsync(kind, id, token, state);
            return tree;
        }
        // Formats a minute offset as a clock time after its day offset has been used to choose the
        // displayed date.
        string? Time(int? minute) => minute.HasValue ? $"{minute.Value % 1440 / 60:00}:{minute.Value % 60:00}" : null;
        // Places timed leaves on their offset day and keeps untimed leaves visible across the
        // occurrence's span.
        bool OnDay(PlanLeaf leaf, DateOnly origin, int days) => leaf.Minutes.HasValue ? origin.AddDays(leaf.Minutes.Value / 1440) == date : date >= origin && date <= origin.AddDays(days);
        foreach (var routine in data.Routines)
        {
            var tree = await Tree("R", routine.Id);
            var span = PlanTiming.Lookback(tree.Root,routine.ScheduleOptions);
            // Look back by the plan extent: a leaf displayed today may belong to a routine that
            // started on an earlier date.
            for (var origin = date.AddDays(-span); origin <= date; origin = origin.AddDays(1))
            {
                var day = data.DayOverrides.FirstOrDefault(d => d.Date == origin);
                var classification = ScheduleRules.Classify(origin, data.Settings, day, data.BankHolidays.Any(h => h.Date == origin));
                var explicitDate = data.RoutineDates.FirstOrDefault(d => d.RoutineId == routine.Id && d.Date == origin);
                if (!(explicitDate?.IsIncluded ?? ScheduleRules.Matches(routine, origin, classification.Holiday, classification.Workday))) continue;
                var occurrence = PlanTiming.ForOccurrence(tree.Root,routine,explicitDate,origin);
                var leaves = PlanTiming.Flatten(occurrence);
                var occurrenceSpan=Math.Max(0,PlanTiming.End(occurrence)/1440);
                if (origin.AddDays(occurrenceSpan)<date) continue;
                roots.Add(routine with {OriginDate=origin, OccurrenceTime=Time(occurrence.Start)});
                foreach (var leaf in leaves.Where(l => OnDay(l, origin, occurrenceSpan)))
                {
                    var done = state.Completions.Find(c => c.Kind == "R" && c.Id == routine.Id && c.Origin == origin && c.Path == leaf.Path);
                    var sessionKey=$"R:{routine.Id}:{origin:yyyy-MM-dd}:{leaf.Path}";
                    var workout=leaf.Type=="Workout"?state.Sessions?.FirstOrDefault(w=>w.SessionKey==sessionKey):null;
                    var isDone = leaf.Type == "Workout" ? workout?.IsFinalized == true : done is not null;
                    // The source, origin date and full placement path form the action identity;
                    // titles and referenced content IDs are not unique.
                    var key = $"R:{routine.Id}:{origin:yyyy-MM-dd}:{leaf.Path}";
                    result.Add(new(key, "R", routine.Id, origin, leaf.Path, leaf.Title, leaf.Type, leaf.Group, Time(leaf.Minutes), leaf.ImmediatelyAfter,
                        leaf.Type == "Workout" ? $"/Workouts/Log/{workout?.WorkoutId}" : $"/Routines/Details/{leaf.SourceRoutineId ?? routine.Id}?item={leaf.SourceKey}", isDone,
                        leaf.Type == "Workout" ? workout?.FinishedAtUtc : done?.CompletedAtUtc, done?.Sequence ?? 0, leaf.Type != "Workout", false, null, null, leaf.RoutineId?.ToString(), SourceRoutineId:leaf.SourceRoutineId??routine.Id));
                }
            }
        }
        foreach (var entry in entryData.Entries.Where(e => e.IsScheduled && e.Type != "P"))
        {
            var list = entry.Type is "O" or "R";
            var tree = list ? PlanTreeService.EntryTree(entry,state.Timings.Find(t=>t.Kind=="E"&&t.Id==entry.Id)?.Times??[]) : null;
            // Include the latest completed list snapshot when calculating spillover, so later
            // template edits cannot move or rename completed work.
            var frozen = PlanTreeService.FrozenEntry(entry);
            var frozenTree = frozen is not null ? PlanTreeService.EntryTree(frozen, frozen.PlanTimes ?? []) : null;
            var span = Math.Max(tree is null ? 0 : PlanTreeService.Span(tree), frozenTree is null ? 0 : PlanTreeService.Span(frozenTree));
            for (var origin = date.AddDays(-span); origin <= date; origin = origin.AddDays(1))
            {
                if (!rules.Occurs(entry, origin)) continue;
                var active = rules.Active(entry, origin); var completed = rules.Completed(entry, origin);
                var actual = list ? await entries.GetAsync(entry.Id, origin, false, token) : null;
                var start = rules.Times(entry, origin).Start;
                var definition = actual?.Entry ?? entry;
                var isFrozen = frozen is not null && origin == entry.CompletedThroughDate;
                if (definition.PlanTimes is not null || isFrozen)
                {
                    start = PlanTreeService.OccurrenceTime(definition, origin);
                }
                // Build a fresh occurrence tree before shifting it to that weekday's start. The
                // cached definition must not accumulate shifts across dates.
                var node = tree is null ? null : definition.PlanTimes is not null || isFrozen
                    ? PlanTreeService.EntryTree(definition, definition.PlanTimes ?? [], start)
                    : System.Text.Json.JsonSerializer.Deserialize<PlanNode>(System.Text.Json.JsonSerializer.Serialize(tree))!;
                if (node is not null && start is null && definition.Dates.Any(d=>d.Date==origin&&d.OverrideTime))
                    node.Start=null;
                if (node is not null && start is not null)
                {
                    var minute = EntryRules.ParseTime(start).Hour * 60 + EntryRules.ParseTime(start).Minute;
                    PlanTiming.Shift(node, minute - (node.Start ?? 0)); node.Start = minute;
                }
                var leaves = node is null ? new[] { new PlanLeaf("root", entry.Title, entry.Type == "A" ? "Appointment / event" : "To-do", start is null ? null : EntryRules.ParseTime(start).Hour * 60 + EntryRules.ParseTime(start).Minute, false, "", null) } : PlanTiming.Flatten(node);
                var actualSpan = leaves.Where(l => l.Minutes.HasValue).Select(l => l.Minutes!.Value / 1440).DefaultIfEmpty(0).Max();
                foreach (var leaf in leaves.Where(l => OnDay(l, origin, actualSpan)))
                {
                    // Checklist leaves refer to stable item GUIDs, whereas routine leaves use
                    // placement paths. Preserve that distinction when routing checks.
                    var itemId = list ? leaf.Path.Split('/').Last()[1..] : null;
                    var item = actual?.Items.FirstOrDefault(i => i.Id.ToString("D") == itemId);
                    var attended = entry.Outcomes.Any(o => o.Date == origin && o.IsFulfilled);
                    var done = list ? item?.IsChecked == true : entry.Type == "A" ? attended : completed;
                    var progress = state.Completions.Find(c => c.Kind == "E" && c.Id == entry.Id && c.Origin == origin && c.Path == leaf.Path);
                    result.Add(new($"E:{entry.Id}:{origin:yyyy-MM-dd}:{leaf.Path}", "E", entry.Id, origin, leaf.Path, leaf.Title, leaf.Type, leaf.Group, Time(leaf.Minutes), leaf.ImmediatelyAfter,
                        entry.Type == "A" ? $"/Schedule/Day?date={origin:yyyy-MM-dd}&entry={entry.Id}" : $"/Todos/Details/{entry.Id}?date={origin:yyyy-MM-dd}", done,
                        item?.CompletedAtUtc ?? progress?.CompletedAtUtc ?? (completed ? entry.CompletedAtUtc : null), progress?.Sequence ?? 0, true,
                        entry.Type == "A" ? origin > Today || origin < Today.AddDays(-5) : !active,
                        entry.Version, Convert.ToBase64String(entryData.Settings.Version), itemId,
                        !done && (entry.Type == "S" || list && actual!.Items.Count(i => !i.IsChecked) == 1)));
                }
            }
        }
        foreach(var link in (state.PermanentDates??[]).Where(l=>l.Date==date))
        {
            var entry=entryData.Entries.FirstOrDefault(e=>e.Id==link.EntryId&&e.Type=="P");
            if(entry is null)continue;
            result.Add(new($"E:{entry.Id}:{date:yyyy-MM-dd}:permanent","E",entry.Id,date,"permanent",entry.Title,"Permanent list","",link.Time,false,
                $"/Todos/Details/{entry.Id}",false,null,0,false,false,entry.Version,null,null));
        }
        var overdue=date==Today?entryData.Entries.Where(e=>e.Type is "S" or "O" && e.IsScheduled && e.Date<Today && e.CompletedAtUtc is null)
            .OrderBy(e=>e.Date).ThenBy(e=>e.Id).Select(e=>new OverduePlanItem(e.Id,e.Title,e.Type,e.Date!.Value,$"/Todos/Details/{e.Id}?date={e.Date:yyyy-MM-dd}")).ToArray():[];
        var dateOverride=data.DayOverrides.FirstOrDefault(d=>d.Date==date);
        var dayClassification=ScheduleRules.Classify(date,data.Settings,dateOverride,data.BankHolidays.Any(h=>h.Date==date));
        var context=new PlanCalendarContext(dayClassification.Holiday,dayClassification.Workday,data.BankHolidays.FirstOrDefault(h=>h.Date==date)?.Name,roots,
            (await entries.CalendarAsync(date,date,token)).Items,dateOverride,data.RoutineDates.Where(d=>d.Date>=date.AddDays(-30)&&d.Date<=date).ToArray());
        return new(date, Today, rules.MaxDate, result.OrderBy(i => i.Time is null).ThenBy(i => i.Time).ToArray(),"Live",null,overdue,context);
    }
    /// <summary>
    /// Reloads the day plan, revalidates the selected item and dispatches its completion or
    /// attendance action.
    /// </summary>
    public async Task CheckAsync(DayPlanCheck input, CancellationToken token)
    {
        // Rebuild the current day plan before trusting a submitted key, lock flag or action type
        // from the browser.
        var view = await GetAsync(input.Date, token);
        var item = view.Items.SingleOrDefault(i => i.Key == input.Key) ?? throw new ArgumentException("This item is no longer on the day plan. Reload.");
        if (!item.CanCheck || item.IsLocked) throw new ArgumentException("This item is locked.");
        if (item.Kind == "E")
        {
            if (input.Selected && item.ConfirmCompletion && !input.Confirm) throw new ArgumentException("Confirm completion of the whole to-do or list.");
            var action = item.Type == "Appointment / event" ? "Attend" : item.ItemId is null || input.Selected && item.ConfirmCompletion ? "Complete" : "Check";
            await entries.ActionAsync(item.Id, new EntryAction { Action = action, ExpectedVersion = item.Version!, CalendarVersion = item.CalendarVersion!, Date = item.Origin, ItemId = action == "Check" ? Guid.Parse(item.ItemId!) : null, Selected = input.Selected }, token);
        }
        if (item.Kind == "R") await plans.CheckAsync(item.Kind, item.Id, item.Origin, item.Path, input.Selected, token);
    }
    /// <summary>
    /// Revalidates a daily-plan workout card and opens or creates the linked gym log for that day.
    /// </summary>
    public async Task<int> OpenWorkoutAsync(DayPlanCheck input, CancellationToken token)
    {
        if(input.Date>Today)throw new ArgumentException("New workout logs can only be created for today. Future planned sessions cannot be started yet.");
        var view = await GetAsync(input.Date, token);
        if(view.HistoryStatus=="Unavailable")throw new ArgumentException("No captured workout is available for this past day. New logs can only be created for today; older logs remain in training history.");
        var item = view.Items.SingleOrDefault(i => i.Key == input.Key && i.Type == "Workout") ?? throw new ArgumentException("Choose a workout on this day plan.");
        return await plans.OpenWorkoutAsync(int.Parse(item.ItemId!), input.Date, item.Key, token);
    }
}
