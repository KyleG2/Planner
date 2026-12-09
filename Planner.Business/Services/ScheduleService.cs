// Planner.Business/Services/ScheduleService.cs
// Expands calendar rules and explicit date choices into month views and validates versioned calendar
// edits. Called by the API and backed by Planner.DataAccess contracts and repositories.

using Planner.Business.Models.Schedule;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Schedule;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>
/// Expands calendar rules and explicit date choices into month views and validates versioned calendar
/// edits.
/// </summary>
public sealed class ScheduleService(IScheduleRepository repository, TimeProvider clock, PlanTreeService? trees = null, IPlanRepository? plans = null)
{
    private static readonly TimeZoneInfo London = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), London).DateTime);

    /// <summary>
    /// Builds a Monday-first six-week calendar with effective day types, explicit date choices and
    /// multi-day routine origins.
    /// </summary>
    public async Task<ScheduleView> GetAsync(int? year, int? month, CancellationToken cancellationToken = default, bool includeEstimates = false)
    {
        var today = Today;
        var maxDate = ScheduleRules.MaxDate(today);
        if (year is < 1900 or > 9998 || month is < 1 or > 12) throw new ArgumentException("Choose a valid month and year from 1900 onwards.");
        var first = new DateOnly(year ?? today.Year, month ?? today.Month, 1);
        if (first > maxDate) throw new ArgumentException("Choose a month within the next 24 months.");
        // Render a fixed six-week Monday-first grid. Fetch thirty preceding days as well so multi-
        // day routine origins can be evaluated.
        var start = first.AddDays(-(((int)first.DayOfWeek + 6) % 7));
        var end = start.AddDays(41);
        var data = await repository.GetAsync(start.AddDays(-30), end, cancellationToken);
        var overrides = data.DayOverrides.ToDictionary(d => d.Date);
        var holidays = data.BankHolidays.ToDictionary(d => d.Date);
        var routineDates = data.RoutineDates.ToDictionary(d => (d.Date, d.RoutineId));
        var spans = new Dictionary<int,int>();
        var roots = new Dictionary<int,Planner.Business.Models.Plans.PlanNode>();
        if (trees is not null && plans is not null) {
            var state = await plans.GetAsync(cancellationToken);
            foreach (var routine in data.Routines) {
                var root=(await trees.GetAsync("R",routine.Id,cancellationToken,state)).Root;
                roots[routine.Id]=root;
                spans[routine.Id]=Math.Min(30,1+Math.Max(0,PlanTiming.End(root)/1440));
            }
        }
        var captured=new Dictionary<DateOnly,Planner.Business.Models.Plans.DayPlanView>();
        if(plans is not null && start<today){
            var history=await plans.FeatureAsync("HistoryRange",new {start,end},cancellationToken);
            foreach(var row in history.EnumerateArray())captured[DateOnly.Parse(row.GetProperty("date").GetString()!,System.Globalization.CultureInfo.InvariantCulture)]=
                System.Text.Json.JsonSerializer.Deserialize<Planner.Business.Models.Plans.DayPlanView>(row.GetProperty("content").GetRawText(),new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web))!;
        }
        var days = new List<ScheduleDay>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            overrides.TryGetValue(date, out var day);
            holidays.TryGetValue(date, out var bankHoliday);
            var (holiday, workday) = ScheduleRules.Classify(date, data.Settings, day, bankHoliday is not null);
            var routines = new List<ScheduledRoutineData>();
            var excluded = new List<ScheduledRoutineData>();
            foreach (var routine in data.Routines)
            {
                // Evaluate each possible origin using that origin's day category. A continuation day
                // does not independently reschedule the source routine.
                for (var origin = date.AddDays(-spans.GetValueOrDefault(routine.Id)); origin <= date; origin = origin.AddDays(1)) {
                    overrides.TryGetValue(origin, out var originDay);
                    var category = ScheduleRules.Classify(origin, data.Settings, originDay, holidays.ContainsKey(origin));
                    routineDates.TryGetValue((origin,routine.Id),out var selected);
                    if (roots.TryGetValue(routine.Id,out var root) && origin<date &&
                        origin.AddDays(Math.Max(0,PlanTiming.End(PlanTiming.ForOccurrence(root,routine,selected,origin))/1440))<date) continue;
                    if (routineDates.TryGetValue((origin, routine.Id), out var explicitDate)) {
                        if (explicitDate.IsIncluded) routines.Add(routine with { OriginDate = origin });
                        else if (origin == date) excluded.Add(routine);
                    } else if (ScheduleRules.Matches(routine, origin, category.Holiday, category.Workday)) routines.Add(routine with { OriginDate = origin });
                }
            }
            days.Add(new ScheduleDay(date, holiday, workday, day?.ManualHoliday ?? false, day?.WorkdayOverride,
                bankHoliday?.Name, date >= today && date <= maxDate, routines, excluded));
        }
        var warning = !data.Settings.BankHolidaysAreDaysOff ? null
            : data.Settings.BankHolidaysLastUpdatedUtc is null ? "Bank holidays have not been downloaded yet. Only your manually selected holidays are currently applied. Refresh bank holidays in Settings."
            : first.Year > data.Settings.BankHolidayThroughYear ? "Bank holidays for this year have not yet been published in the downloaded GOV.UK calendar. Your manual holidays still apply."
            : clock.GetUtcNow().UtcDateTime - data.Settings.BankHolidaysLastUpdatedUtc > TimeSpan.FromDays(7) ? "The bank-holiday calendar has not been refreshed for over a week. Cached dates are still being used; you can retry in Settings." : null;
        if(plans is not null)days=days.Select(day=>day.Date>=today?day:captured.TryGetValue(day.Date,out var saved)&&saved.Calendar is not null
            ? day with {Routines=saved.Calendar.Routines,ExcludedRoutines=[],IsHoliday=saved.Calendar.IsHoliday,IsWorkday=saved.Calendar.IsWorkday,
                BankHolidayName=saved.Calendar.BankHolidayName,ManualHoliday=saved.Calendar.DayOverride?.ManualHoliday??false,WorkdayOverride=saved.Calendar.DayOverride?.WorkdayOverride,CanEdit=false,HistoryStatus="Captured"}
            : includeEstimates ? day with {CanEdit=false,HistoryStatus="Estimated"}
            : day with {Routines=[],ExcludedRoutines=[],IsHoliday=false,IsWorkday=false,BankHolidayName=null,CanEdit=false,HistoryStatus="Unavailable"}).ToList();
        return new ScheduleView(first, today, maxDate, data.Settings, days, data.Routines, warning);
    }

    /// <summary>
    /// Validates settings and selected dates, expands inclusive holiday ranges and submits one
    /// versioned calendar operation.
    /// </summary>
    public async Task EditAsync(ScheduleEdit edit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(edit);
        if (edit.ExpectedVersion is not { Length: 8 }) throw new ArgumentException("Reload this page before saving your changes.");
        if (edit.Dates is null || edit.Ranges is null || edit.Dates.Any(d => d is null) || edit.Ranges.Any(r => r is null)) throw new ArgumentException("Provide valid dates and ranges.");
        var today = Today; var maxDate = ScheduleRules.MaxDate(today);
        if (edit.Dates.Count > 800 || edit.Ranges.Count > 100) throw new ArgumentException("Too many dates or ranges in one request.");
        var dates = new Dictionary<DateOnly, bool?>();
        foreach (var date in edit.Dates)
        {
            // Past occurrences may be hidden or restored without creating new past plans; new
            // explicit inclusions remain constrained to today onward.
            var hideOrRestore = edit.Action == "RoutineDates" && date.Selected != true;
            if (date.Date < new DateOnly(1900, 1, 1) || date.Date > maxDate || date.Date < today && !hideOrRestore)
                throw new ArgumentException($"New plans must be between {today:dd MMM yyyy} and {maxDate:dd MMM yyyy}.");
            if (!dates.TryAdd(date.Date, date.Selected)) throw new ArgumentException("Each date may appear only once.");
        }
        if (edit.Ranges.Count > 0 && (edit.Action != "Days" || edit.Kind != "H")) throw new ArgumentException("Date ranges are only supported when setting holidays.");
        // Expand inclusive holiday ranges into the same date dictionary as manual selections,
        // producing one atomic save payload.
        foreach (var range in edit.Ranges)
        {
            if (range.Start < today || range.End < range.Start || range.End > maxDate) throw new ArgumentException($"Holiday ranges must start today or later, end on or after their start, and finish by {maxDate:dd MMM yyyy}.");
            for (var date = range.Start; date <= range.End; date = date.AddDays(1)) dates[date] = true;
        }
        if (edit.Action is "Days" or "RoutineDates" && dates.Count == 0) throw new ArgumentException("Select at least one date.");
        if (edit.Kind is not (null or "W" or "H") || edit.WeekdayMode is not (null or "O" or "A")) throw new ArgumentException("Choose a valid day category and weekday combination.");
        var interval = edit.IntervalEvery is not null || edit.IntervalUnit is not null || edit.IntervalStartDate is not null;
        if (edit.Action == "Rule")
        {
            if (edit.RoutineId is null or <= 0) throw new ArgumentException("Choose a routine.");
            if (interval)
            {
                if (edit.IntervalEvery is null or < 1 or > 999 || edit.IntervalUnit is not ("D" or "W" or "M" or "Y") ||
                    edit.IntervalStartDate is null || edit.IntervalStartDate < new DateOnly(1900, 1, 1) || edit.IntervalStartDate > maxDate ||
                    edit.Kind is not null || edit.WeekdayMask is not null || edit.WeekdayMode is not null)
                    throw new ArgumentException("Choose an interval of 1 to 999, a unit and a starting date. Interval repeats replace weekday and day-category rules.");
                if (edit.IntervalStartDate < today)
                {
                    var existing = (await repository.GetAsync(today, today, cancellationToken)).Routines.SingleOrDefault(r => r.Id == edit.RoutineId);
                    if (existing?.IntervalStartDate != edit.IntervalStartDate)
                        throw new ArgumentException("A new starting date must be today or later. An existing interval may keep its earlier starting date.");
                }
            }
            else if (edit.WeekdayMask is 0 or > 127 || (edit.Kind is null && edit.WeekdayMask is null) ||
                (edit.Kind is not null && edit.WeekdayMask is not null ? edit.WeekdayMode is null : edit.WeekdayMode is not null))
                throw new ArgumentException("Select a day category or weekdays, and choose how they combine.");
        }
        else if (interval) throw new ArgumentException("Interval fields belong to a routine repeat rule.");
        if (edit.Action == "Settings" && (edit.BankHolidaysAreDaysOff is null || edit.BankHolidayRegion is not ("england-and-wales" or "scotland" or "northern-ireland")))
            throw new ArgumentException("Choose a UK bank-holiday region and whether bank holidays are days off.");
        await repository.EditAsync(new ScheduleEditData(edit.Action, edit.ExpectedVersion,
            dates.Select(d => new CalendarDateChange(d.Key, d.Value)).ToArray(), edit.Kind, edit.RoutineId,
            edit.WeekdayMask, edit.WeekdayMode, edit.BankHolidaysAreDaysOff, edit.BankHolidayRegion, edit.IntervalEvery, edit.IntervalUnit, edit.IntervalStartDate), cancellationToken);
    }
}
