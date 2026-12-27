// Planner.Business/Services/PlannerEntryService.cs
// Validates entry definitions and actions and projects recurring definitions into dated views,
// search cards and calendar items. Called by the API and backed by Planner.DataAccess contracts and
// repositories.

using Planner.Business.Models.Entries;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>
/// Validates entry definitions and actions and projects recurring definitions into dated views,
/// search cards and calendar items.
/// </summary>
public sealed class PlannerEntryService(IPlannerEntryRepository repository, TimeProvider clock, PlanTreeService? trees = null, IPlanRepository? plans = null)
{
    // GetPlannerData already includes ordered checklist items. Reuse that snapshot
    // instead of opening another SQL transaction per list on every calendar/search read.
    private Planner.Business.Models.Plans.PlanNode? ListTiming(PlannerEntryData entry,Planner.DataAccess.Contracts.Plans.PlanStateData? state)
    {
        if(trees is null || entry.Type is not ("O" or "R")) return null;
        return PlanTreeService.EntryTree(entry,state?.Timings.Find(t=>t.Kind=="E" && t.Id==entry.Id)?.Times??[]);
    }

    /// <summary>
    /// Derives London planning boundaries and encodes the settings version used to guard entry edits.
    /// </summary>
    private EntryContext Context(PlannerEntrySnapshot data)
    {
        var rules = new EntryRules(data, clock.GetUtcNow());
        return new(rules.Today, rules.MaxDate, Convert.ToBase64String(data.Settings.Version));
    }
    /// <summary>
    /// Loads the calendar context required by a new entry form or management action.
    /// </summary>
    public async Task<EntryContext> ContextAsync(CancellationToken token)
    {
        var snapshot=await repository.GetAsync(null,token);
        var context=Context(snapshot);
        var days=snapshot.DayOverrides.ToDictionary(d=>d.Date);
        var bank=snapshot.BankHolidays.Select(d=>d.Date).ToHashSet();
        var holidays=new List<DateOnly>(); var workdays=new List<DateOnly>();
        for (var date=context.Today;date<=context.MaxDate;date=date.AddDays(1)) {
            var category=ScheduleRules.Classify(date,snapshot.Settings,days.GetValueOrDefault(date),bank.Contains(date));
            if(category.Holiday) holidays.Add(date);
            if(category.Workday) workdays.Add(date);
        }
        return context with {Holidays=holidays,Workdays=workdays};
    }
    /// <summary>
    /// Builds the requested occurrence or template view, including frozen completed content and date-
    /// specific checklist progress.
    /// </summary>
    public async Task<EntryView> GetAsync(int id, DateOnly? date, bool template, CancellationToken token)
    {
        if (id < 1) throw new ArgumentException("Choose a valid entry.");
        var data = await repository.GetAsync(id, token);
        var entry = data.Entries.Single(); var rules = new EntryRules(data, clock.GetUtcNow());
        if (template && entry.Type != "R") throw new ArgumentException("Only reusable lists have a separate template.");
        date ??= rules.DefaultOccurrence(entry);
        if (!template && entry.IsRecurring && entry.IsScheduled && date is not null && !rules.Occurs(entry, date.Value))
            throw new ArgumentException("This list does not occur on the selected date. Open it from To-dos search to see its current occurrence.");
        var active = template || rules.Active(entry, date);
        var completed = !template && rules.Completed(entry, date);
        var displayedItems = entry.Items;
        // The latest completed reusable occurrence displays its frozen title, items and timings
        // rather than today's editable template.
        if (!template && entry.Type == "R" && date == entry.CompletedThroughDate && entry.CompletedSnapshot is not null)
        {
            var frozen = System.Text.Json.JsonSerializer.Deserialize<PlannerEntryData>(entry.CompletedSnapshot);
            if (frozen is not null)
            {
                entry.Title = frozen.Title; displayedItems = frozen.Items;
                entry.Items = frozen.Items;
                entry.PlanTimes = frozen.PlanTimes;
                entry.Time = frozen.Time; entry.SameTimeEveryDay = frozen.SameTimeEveryDay; entry.Times = frozen.Times;
            }
        }
        // Scheduled reusable lists store checks per occurrence. Template mode deliberately hides
        // progress; other list types retain their own item checks.
        var items = displayedItems.Select(item => item with
        {
            IsChecked = template ? false : entry.Type == "R" && entry.IsScheduled
                ? completed || entry.Progress.Any(p => p.Date == date && p.ItemId == item.Id) : item.IsChecked
            , CompletedAtUtc = entry.Type == "R" && entry.IsScheduled && !completed ? entry.Progress.FirstOrDefault(p => p.Date == date && p.ItemId == item.Id)?.CompletedAtUtc : item.CompletedAtUtc
        }).ToArray();
        var nextFrom = rules.Today;
        if (entry.IsRecurring && entry.CompletedThroughDate >= nextFrom) nextFrom = entry.CompletedThroughDate.Value.AddDays(1);
        var next = rules.Next(entry, nextFrom);
        if (entry.Type == "A" && next is DateOnly appointment && !rules.Active(entry, appointment)) next = rules.Next(entry, appointment.AddDays(1));
        return new(entry, Context(data), template ? null : date, next, active, !template && !active && entry.Type != "P",
            !template && !active && !completed && entry.Type is not ("A" or "T"), template, items);
    }
    /// <summary>
    /// Filters entry definitions by scope, dates and activity, accounting for multi-day occurrences
    /// before paginating cards.
    /// </summary>
    public static bool MatchesType(string stored, string? selected) => selected switch
    { "single" => stored is "S" or "T", "list" => stored is "O" or "R", "permanent" => stored == "P", _ => stored == selected };
    public async Task<EntrySearch> SearchAsync(string? name, string? type, bool activeOnly, DateOnly? start, DateOnly? end,
        int page, string scope, CancellationToken token, string sort = "modified")
    {
        if (sort is not ("modified" or "name" or "nameDesc")) throw new ArgumentException("Choose a valid sort order.");
        if (page < 1 || name?.Length > 150 || type is not (null or "" or "S" or "O" or "R" or "P" or "T" or "A" or "single" or "list" or "permanent") || scope is not ("todos" or "all" or "scheduled" or "schedulable" or "scheduledTodos"))
            throw new ArgumentException("Choose valid search options.");
        var data = await repository.GetAsync(null, token); var rules = new EntryRules(data, clock.GetUtcNow());
        start ??= end; end ??= start;
        if (start is DateOnly lower && (lower.Year < 1900 || end < lower || end > rules.MaxDate)) throw new ArgumentException("Choose a valid date range within the calendar limit.");
        var cards = new List<EntryCard>();
        var planState = (start.HasValue || scope is "scheduledTodos" or "scheduled" or "schedulable") && plans is not null ? await plans.GetAsync(token) : null;
        foreach (var entry in data.Entries)
        {
            if (scope == "todos" && entry.Type == "A" || scope == "scheduled" && !entry.IsScheduled) continue;
            if(entry.Type=="P"){
                if(!string.IsNullOrWhiteSpace(name)&&!entry.Title.Contains(name.Trim(),StringComparison.OrdinalIgnoreCase)||!string.IsNullOrEmpty(type)&&!MatchesType("P",type))continue;
                var links=(planState?.PermanentDates??[]).Where(l=>l.EntryId==entry.Id&&(!start.HasValue||l.Date>=start&&l.Date<=end)).OrderBy(l=>l.Date).ToArray();
                if((scope is "scheduled" or "scheduledTodos"||start.HasValue)&&links.Length==0)continue;
                var permanentActive=rules.Active(entry,null);if(activeOnly&&!permanentActive)continue;
                cards.Add(new(entry.Id,entry.Title,"P",links.FirstOrDefault()?.Date,links.FirstOrDefault()?.Time,entry.ModifiedOnUtc,permanentActive,links.Length>0,entry.Version,false,false));continue;
            }
            if (scope is "schedulable" or "scheduledTodos" && entry.Type is not ("S" or "T" or "O" or "R")) continue;
            if (scope == "scheduledTodos" && !entry.IsScheduled) continue;
            if (!string.IsNullOrEmpty(type) && !MatchesType(entry.Type,type) || !string.IsNullOrWhiteSpace(name) && !entry.Title.Contains(name.Trim(), StringComparison.OrdinalIgnoreCase)) continue;
            var date = rules.DefaultOccurrence(entry);
            if (start is DateOnly from && end is DateOnly to)
            {
                var tree = ListTiming(entry,planState);
                // Compare current and preserved completed timing extents so historical completed
                // content remains discoverable after template changes.
                var frozen = PlanTreeService.FrozenEntry(entry);
                var frozenTree = frozen is not null ? PlanTreeService.EntryTree(frozen, frozen.PlanTimes ?? []) : null;
                var span = Math.Max(tree is null ? 0 : PlanTreeService.Span(tree), frozenTree is null ? 0 : PlanTreeService.Span(frozenTree));
                date = null;
                // Search the origin dates before the requested range too: a long checklist can start
                // earlier and still contain work inside the filter.
                for (var candidate = from.AddDays(-span) < entry.CreatedDate ? entry.CreatedDate : from.AddDays(-span); candidate <= to; candidate = candidate.AddDays(1))
                    if (rules.Occurs(entry, candidate) && (!activeOnly || rules.Active(entry, candidate)))
                    {
                        var occurrence = candidate == entry.CompletedThroughDate && frozenTree is not null ? frozenTree : tree;
                        var startTime = candidate == entry.CompletedThroughDate && frozenTree is not null ? PlanTreeService.OccurrenceTime(frozen!, candidate) : rules.Times(entry, candidate).Start;
                        var shift = startTime is null || occurrence is null ? 0 : EntryRules.ParseTime(startTime).Hour * 60 + EntryRules.ParseTime(startTime).Minute - (occurrence.Start ?? 0);
                        // Shift the tree extent to this occurrence's actual start before deciding
                        // which displayed calendar dates it spans.
                        var actualSpan = occurrence is null ? 0 : Math.Max(0, (PlanTiming.End(occurrence) + shift) / 1440);
                        if (candidate.AddDays(actualSpan) >= from) { date = candidate; break; }
                    }
                if (date is null) continue;
            }
            var active = rules.Active(entry, date);
            if (activeOnly && !active) continue;
            cards.Add(new(entry.Id, entry.Title, entry.Type, date, date is DateOnly d ? rules.Times(entry, d).Start : entry.Time,
                entry.ModifiedOnUtc, active, entry.IsScheduled, entry.Version, entry.IsRecurring, entry.IsAllDay));
        }
        const int pageSize = 12;
        var total = cards.Count; var pages = Math.Max(1, (total + pageSize - 1) / pageSize); page = Math.Min(page, pages);
        var ordered = sort == "name" ? cards.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id)
            : sort == "nameDesc" ? cards.OrderByDescending(c => c.Title, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Id)
            : cards.OrderByDescending(c => c.ModifiedOnUtc).ThenByDescending(c => c.Id);
        return new(ordered.Skip((page - 1) * pageSize).Take(pageSize).ToArray(), total, page, pages, Context(data));
    }
    /// <summary>
    /// Expands entries over the requested calendar range and retains each multi-day occurrence's
    /// original date.
    /// </summary>
    public async Task<CalendarEntries> CalendarAsync(DateOnly start, DateOnly end, CancellationToken token)
    {
        var data = await repository.GetAsync(null, token); var rules = new EntryRules(data, clock.GetUtcNow());
        if (start.Year < 1900 || end < start || end.DayNumber - start.DayNumber > 42 || start > rules.MaxDate)
            throw new ArgumentException("Choose up to 43 calendar days.");
        var items = new List<CalendarEntry>();
        var planState = plans is null ? null : await plans.GetAsync(token);
        foreach (var entry in data.Entries) {
            var tree = ListTiming(entry,planState);
            var frozen = PlanTreeService.FrozenEntry(entry);
            var frozenTree = frozen is not null ? PlanTreeService.EntryTree(frozen, frozen.PlanTimes ?? []) : null;
            var span = Math.Max(tree is null ? 0 : PlanTreeService.Span(tree), frozenTree is null ? 0 : PlanTreeService.Span(frozenTree));
            for (var date = start.AddDays(-span); date <= end; date = date.AddDays(1))
                if (rules.Occurs(entry, date))
                {
                    var times = rules.Times(entry, date);
                    var title = entry.Type == "R" && date == entry.CompletedThroughDate && entry.CompletedSnapshot is not null
                        ? System.Text.Json.JsonSerializer.Deserialize<PlannerEntryData>(entry.CompletedSnapshot)?.Title ?? entry.Title : entry.Title;
                    var occurrence = date == entry.CompletedThroughDate && frozenTree is not null ? frozenTree : tree;
                    var startTime = date == entry.CompletedThroughDate && frozenTree is not null ? PlanTreeService.OccurrenceTime(frozen!, date) : times.Start;
                    var actualSpan = occurrence is null ? 0 : Math.Max(0,(PlanTiming.End(occurrence) + (startTime is null ? 0 : EntryRules.ParseTime(startTime).Hour*60 + EntryRules.ParseTime(startTime).Minute - (occurrence.Start ?? 0))) / 1440);
                    for (var shown = date < start ? start : date; shown <= date.AddDays(actualSpan) && shown <= end; shown = shown.AddDays(1))
                        items.Add(new(entry.Id, title, entry.Type, shown, shown == date ? startTime : null, times.End, rules.Active(entry, date),
                            rules.Completed(entry, date), entry.Location, entry.Attendees, entry.Version, entry.IsRecurring, entry.Type == "A" && times.Start is null, entry.Outcomes.Any(o => o.Date == date && o.IsFulfilled), date));
                }
        }
        foreach(var link in (planState?.PermanentDates??[]).Where(l=>l.Date>=start&&l.Date<=end)){
            var entry=data.Entries.FirstOrDefault(e=>e.Id==link.EntryId&&e.Type=="P");if(entry is null)continue;
            items.Add(new(entry.Id,entry.Title,"P",link.Date,link.Time,null,true,false,null,null,entry.Version,false,false,false,link.Date));
        }
        if(plans is not null&&start<rules.Today){
            var history=await plans.FeatureAsync("HistoryRange",new {start,end},token);
            items.RemoveAll(item=>item.Date<rules.Today);
            foreach(var row in history.EnumerateArray()){
                var captured=System.Text.Json.JsonSerializer.Deserialize<Planner.Business.Models.Plans.DayPlanView>(row.GetProperty("content").GetRawText(),new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
                if(captured?.Date<rules.Today&&captured.Calendar is not null)
                    items.AddRange(captured.Calendar.Entries.Select(item=>{
                        if(item.Type!="A")return item;
                        var origin=item.OriginDate??item.Date;
                        var outcome=data.Entries.FirstOrDefault(e=>e.Id==item.Id)?.Outcomes.FirstOrDefault(o=>o.Date==origin);
                        return outcome is null ? item : item with {IsAttended=outcome.IsFulfilled};
                    }));
            }
        }
        // Hidden occurrences are absent from both the visible projection and date-filtered search.
        // Return their sparse exclusions separately so hiding an empty section cannot hide recovery.
        var hidden = data.Entries.Where(e => e.Type == "P" || e.IsScheduled && e.IsRecurring)
            .SelectMany(e => e.Dates.Where(d => !d.IsIncluded && d.Date >= start && d.Date <= end)
                .Select(d => new HiddenCalendarEntry(e.Id, e.Title, e.Type, d.Date, e.Version,
                    d.Date >= rules.Today && d.Date <= rules.MaxDate &&
                    (e.Type != "R" || e.CompletedThroughDate is null || d.Date > e.CompletedThroughDate))))
            .OrderBy(e => e.Date).ThenBy(e => e.Title).ThenBy(e => e.Id).ToArray();
        return new(items.OrderBy(i => i.Date).ThenBy(i => i.Time).ThenBy(i => i.Title).ToArray(), Context(data), hidden);
    }
    /// <summary>
    /// Validates the definition and existing timing alignment before submitting a versioned create or
    /// update.
    /// </summary>
    public async Task<int> SaveAsync(int? id, SaveEntry input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (id is < 1 || id is null && input.CreationToken == Guid.Empty) throw new ArgumentException("Choose a valid entry or creation token.");
        var data = await repository.GetAsync(id, token);
        var previous = id is null ? null : data.Entries.Single();
        Validate(input.Definition, previous, Context(data));
        if (input.Definition.Assignment is {} json)
        {
            if (id!=null || input.Definition.Type!="A") throw new ArgumentException("Only new appointments accept an initial schedule.");
            var options=System.Text.Json.JsonSerializerOptions.Web;
            var schedule=System.Text.Json.JsonSerializer.Deserialize<Planner.Business.Models.Plans.AssignmentSchedule>(json,options)
                ?? throw new ArgumentException("Invalid appointment schedule.");
            var context=Context(data);
            schedule.Validate(context.Today,context.MaxDate);
            input.Definition.Assignment=System.Text.Json.JsonSerializer.SerializeToElement(schedule,options);
        }
        // Definition edits may retain saved timings. Reject an order that would introduce overlaps;
        // Times & order provides the confirmation workflow for shifts.
        if (previous is not null && previous.Type is "O" or "R" or "P" && plans is not null)
        {
            var timing = (await plans.GetAsync(token)).Timings.Find(t => t.Kind == "E" && t.Id == previous.Id);
            if (timing is not null)
            {
                var proposed = new PlannerEntryData { Type = previous.Type, Title = input.Definition.Title, Time = input.Definition.Time,
                    SameTimeEveryDay = input.Definition.SameTimeEveryDay,
                    Items = input.Definition.Items.Select((i, index) => new EntryItemData(i.Id, i.Text, index + 1, false)).ToList() };
                var tree = PlanTreeService.EntryTree(proposed, timing.Times);
                if (!PlanTiming.Align(tree, false, out var conflict))
                    throw new ArgumentException($"{conflict} Use Times & order to adjust the move.");
                if (PlanTiming.All(tree).Any(n => n.Start is < 0 or >= 44640)) throw new ArgumentException("The shifted list must fit within 31 days.");
            }
        }
        return await repository.SaveAsync(id, input.CreationToken, id is null ? null : Version(input.ExpectedVersion),
            Version(input.CalendarVersion), input.Definition, token);
    }
    /// <summary>
    /// Validates the action and decodes entry/calendar versions before SQL enforces occurrence and
    /// completion rules atomically.
    /// </summary>
    public async Task ActionAsync(int id, EntryAction input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input);
        if (id < 1 || input.Action is not ("Check" or "Complete" or "Reuse" or "RemoveSchedule" or "HideOccurrence" or "Date" or "Delete" or "Attend") || input.ItemId == Guid.Empty)
            throw new ArgumentException("Choose a valid action and entry.");
        await repository.ActionAsync(id, new(input.Action, Version(input.ExpectedVersion), Version(input.CalendarVersion), input.Date, input.ItemId, input.Selected), token);
    }
    /// <summary>
    /// Decodes an eight-byte SQL rowversion from Base64 and asks the client to reload when it is
    /// missing or malformed.
    /// </summary>
    public static byte[] Version(string? value)
    {
        try { var bytes = Convert.FromBase64String(value ?? ""); if (bytes.Length == 8) return bytes; }
        catch (FormatException) { }
        throw new ArgumentException("Reload this page before saving changes.");
    }
    /// <summary>
    /// Normalizes an entry definition and enforces type-specific dates, recurrence, checklist and
    /// appointment-time constraints.
    /// </summary>
    public static void Validate(EntryDefinition definition, PlannerEntryData? previous, EntryContext context)
    {
        ArgumentNullException.ThrowIfNull(definition);
        var d = definition;
        d.Title = d.Title?.Trim() ?? "";
        // Entry type codes: S=single task, O=one-off list, R=reusable list, P=permanent list,
        // T=recurring task, A=appointment/event.
        if (d.Type is not ("S" or "O" or "R" or "P" or "T" or "A") || d.Title.Length is < 1 or > 150 || previous is not null && previous.Type != d.Type)
            throw new ArgumentException("Choose a type and enter a title of 1 to 150 characters.");
        if (previous?.CompletedAtUtc is not null && d.Type is "S" or "O") throw new EntryLockedException();
        if (d.Type is "S" or "O" or "P" && d.IsRecurring || d.Type is "R" or "T" && !d.IsRecurring)
            throw new ArgumentException("Choose a valid recurrence for this type.");
        if (d.Type is "S" or "O" || d.Type == "A" && !d.IsRecurring)
        {
            if (d.Date is null || d.Date > context.MaxDate || d.Date < context.Today && d.Date != previous?.Date)
                throw new ArgumentException("Choose today or a future date within the next 24 months.");
        }
        else if (d.Date is not null) throw new ArgumentException("This type uses weekdays rather than a single date.");
        if (d.Type == "P" && (d.IsScheduled || d.Time is not null || d.EndTime is not null)) throw new ArgumentException("Permanent lists do not appear on the schedule.");
        // Interval recurrence replaces weekday/category matching. Preserve an existing past anchor
        // while forbidding a newly chosen past start.
        var interval = d.IntervalEvery is not null || d.IntervalUnit is not null || d.IntervalStartDate is not null;
        if (interval && (d.Type is not ("R" or "T" or "A") || !d.IsRecurring || d.IntervalEvery is null or < 1 or > 999 || d.IntervalUnit is not ("D" or "W" or "M" or "Y")
            || d.IntervalStartDate is null || d.IntervalStartDate > context.MaxDate || d.IntervalStartDate < context.Today && d.IntervalStartDate != previous?.IntervalStartDate
            || d.DayKind is not null || d.WeekdayMask is not null || d.WeekdayMode is not null))
            throw new ArgumentException("Choose an interval of 1 to 999, a unit and a start date. Interval repeats replace weekday and day-category rules.");
        if (d.IsAllDay && (d.Type != "A" || d.Time is not null || d.EndTime is not null || !d.SameTimeEveryDay))
            throw new ArgumentException("All-day appointments do not have start or end times.");
        if (d.DayKind is not (null or "W" or "H") || d.WeekdayMask is 0 or > 127 || d.WeekdayMode is not (null or "O" or "A") ||
            (!d.IsRecurring && (d.DayKind is not null || d.WeekdayMask is not null)) ||
            (d.DayKind is not null && d.WeekdayMask is not null ? d.WeekdayMode is null : d.WeekdayMode is not null))
            throw new ArgumentException("Choose weekdays, workdays or holidays, and how they combine.");
        if (d.IsScheduled && d.IsRecurring && !interval && d.DayKind is null && d.WeekdayMask is null && previous?.Dates.Any(x => x.IsIncluded) != true)
            throw new ArgumentException("Choose a repeat rule, or turn off Show on the schedule.");
        if (d.Items is null || d.Items.Count > 200 || d.Items.Any(i => i is null || i.Id == Guid.Empty || string.IsNullOrWhiteSpace(i.Text) || i.Text.Trim().Length > 300) ||
            d.Items.Select(i => i.Id).Distinct().Count() != d.Items.Count || d.Type is "S" or "A" or "T" && d.Items.Count != 0)
            throw new ArgumentException("Lists can contain up to 200 distinct items with 1 to 300 characters each.");
        d.Items = d.Items.Select(i => i with { Text = i.Text.Trim() }).ToList();
        d.Time = CleanTime(d.Time); d.EndTime = CleanTime(d.EndTime);
        d.Location = string.IsNullOrWhiteSpace(d.Location) ? null : d.Location.Trim();
        d.Attendees = string.IsNullOrWhiteSpace(d.Attendees) ? null : d.Attendees.Trim();
        if (d.Location?.Length > 250 || d.Attendees?.Length > 1000 || d.Type != "A" && (d.Location is not null || d.Attendees is not null || d.EndTime is not null))
            throw new ArgumentException("Location and attendees belong to appointments; use up to 250 and 1000 characters respectively.");
        if (d.Type == "A" && !d.IsAllDay && d.SameTimeEveryDay && (d.Time is null || d.EndTime is null || d.Time == d.EndTime))
            throw new ArgumentException("Provide different start and end times. An earlier end means the following day.");
        // Per-weekday mode requires exactly one row per Monday-first weekday, even when the
        // recurrence selects only some of those days.
        if (d.Times is null || d.SameTimeEveryDay && d.Times.Count != 0 || !d.SameTimeEveryDay && (!d.IsRecurring || d.Type is not ("A" or "T" or "R") || d.Type == "A" && d.Times.Count != 7 || d.Times.Select(t => t?.Weekday).Distinct().Count() != d.Times.Count))
            throw new ArgumentException("Provide a time for each weekday, or use the same time each day.");
        foreach (var time in d.Times)
        {
            if (time is null || time.Weekday is < 0 or > 6 || CleanTime(time.Start) is null ||
                d.Type == "A" && (CleanTime(time.End) is null || CleanTime(time.Start) == CleanTime(time.End)) || d.Type is "T" or "R" && time.End is not null)
                throw new ArgumentException("Provide valid start and end times for each weekday.");
        }
    }
    /// <summary>
    /// Converts blank clock fields to null and valid times to the consistent seconds-inclusive
    /// storage format.
    /// </summary>
    private static string? CleanTime(string? value) => string.IsNullOrWhiteSpace(value) ? null : EntryRules.ParseTime(value).ToString("HH:mm:ss");
}
