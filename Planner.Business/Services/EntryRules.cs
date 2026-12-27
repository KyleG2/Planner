// Planner.Business/Services/EntryRules.cs
// Date and state rules shared by entries, calendars, daily plans and habit evaluation. Occurrences
// are computed on demand in Europe/London rather than pre-created as rows.

using System.Globalization;
using Planner.DataAccess.Contracts.Entries;
using Planner.DataAccess.Contracts.Schedule;

namespace Planner.Business.Services;

/// <summary>
/// Evaluates recurrence, activity windows and completion against one entry/calendar snapshot.
/// </summary>
/// <remarks>
/// Dates are interpreted in Europe/London. Occurrences are calculated on demand rather than
/// stored as future rows; construct a new evaluator when the snapshot or current time changes.
/// </remarks>
/// <param name="snapshot">Owner-scoped entries, calendar overrides and settings for this evaluation.</param>
/// <param name="now">The current instant, converted to London time for date and activity checks.</param>
public sealed class EntryRules(PlannerEntrySnapshot snapshot, DateTimeOffset now)
{
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/London");
    public DateTime LocalNow { get; } = TimeZoneInfo.ConvertTime(now, Zone).DateTime;
    public DateOnly Today => DateOnly.FromDateTime(LocalNow);
    public DateOnly MaxDate => ScheduleRules.MaxDate(Today);
    private readonly Dictionary<string,Planner.Business.Models.Plans.AssignmentSchedule> series=new();
    private readonly Dictionary<DateOnly, CalendarDayData> days = snapshot.DayOverrides.ToDictionary(d => d.Date);
    private readonly HashSet<DateOnly> holidays = snapshot.BankHolidays.Select(d => d.Date).ToHashSet();

    /// <summary>
    /// Tests scheduling bounds, explicit date overrides and interval or weekday rules for one entry
    /// occurrence.
    /// </summary>
    public bool Occurs(PlannerEntryData entry, DateOnly date)
    {
        if (!entry.IsScheduled || entry.Type == "P" || date < entry.CreatedDate || date > MaxDate) return false;
        if (!entry.IsRecurring) return entry.Date == date;
        // Explicit include/exclude dates outrank automatic recurrence and the preserved completed
        // occurrence.
        var manual = entry.Dates.FirstOrDefault(d => d.Date == date);
        if (manual is not null) return manual.IsIncluded;
        // A deliberate calendar exclusion can hide even a completed occurrence.
        if (entry.Type == "R" && date == entry.CompletedThroughDate && entry.CompletedSnapshot is not null) return true;
        if (date < entry.RuleFrom) return false;
        if (entry.IntervalEvery is int every && entry.IntervalStartDate is DateOnly start)
            return ScheduleRules.IntervalMatches(date, start, every, entry.IntervalUnit);
        days.TryGetValue(date, out var day);
        var (holiday, workday) = ScheduleRules.Classify(date, snapshot.Settings, day, holidays.Contains(date));
        var category = entry.DayKind == "H" ? holiday : entry.DayKind == "W" && workday;
        if (entry.WeekdayMask is null) return category;
        var weekday = (entry.WeekdayMask & ScheduleRules.DayBit(date)) != 0;
        return entry.DayKind is null ? weekday : entry.WeekdayMode == "O" ? category && weekday : category || weekday;
    }
    /// <summary>
    /// Chooses the shared clock times or the Monday-first weekday-specific times for this date.
    /// </summary>
    public (string? Start, string? End) Times(PlannerEntryData entry, DateOnly date)
    {
        if (entry.Dates.FirstOrDefault(d => d.Date == date && d.OverrideTime) is {} selected) return (selected.Time, selected.EndTime);
        if (entry.Type == "A" && entry.IsAllDay) return (null, null);
        if (entry.SameTimeEveryDay && entry.Time!=null && entry.ScheduleOptions is string options) {
            if(!series.TryGetValue(options,out var schedule))
                series[options]=schedule=System.Text.Json.JsonSerializer.Deserialize<Planner.Business.Models.Plans.AssignmentSchedule>(options,System.Text.Json.JsonSerializerOptions.Web)!;
            if(schedule.ClockOn(date) is string at && schedule.ClockSteps?.Count>0) {
                var end=entry.EndTime is null ? null : ParseTime(entry.EndTime).Add(ParseTime(at).ToTimeSpan()-ParseTime(entry.Time).ToTimeSpan()).ToString("HH:mm");
                return (at,end);
            }
        }
        if (entry.SameTimeEveryDay) return (entry.Time, entry.EndTime);
        var row = entry.Times.FirstOrDefault(t => t.Weekday == ((int)date.DayOfWeek + 6) % 7);
        return (row?.Start, row?.End);
    }
    /// <summary>
    /// Finds the latest occurrence that has started; today's timed recurring task remains future
    /// until its start time.
    /// </summary>
    public DateOnly? Latest(PlannerEntryData entry)
    {
        if (!entry.IsScheduled) return null;
        if (!entry.IsRecurring) return entry.Date <= Today ? entry.Date : null;
        for (var date = Today; date >= entry.CreatedDate; date = date.AddDays(-1))
            if (Occurs(entry, date) && (entry.Type != "T" || date < Today || Times(entry, date).Start is not string time || ParseTime(time) <= TimeOnly.FromDateTime(LocalNow))) return date;
        return null;
    }
    /// <summary>
    /// Finds the first scheduled occurrence on or after the supplied date within the planning
    /// horizon.
    /// </summary>
    public DateOnly? Next(PlannerEntryData entry, DateOnly? from = null)
    {
        if (!entry.IsScheduled) return null;
        var start = from ?? Today;
        if (start < entry.CreatedDate) start = entry.CreatedDate;
        if (!entry.IsRecurring) return entry.Date >= start && entry.Date <= MaxDate ? entry.Date : null;
        for (var date = start; date <= MaxDate; date = date.AddDays(1)) if (Occurs(entry, date)) return date;
        return null;
    }
    /// <summary>
    /// Chooses the latest started recurring occurrence, falling forward to the next when none has
    /// started.
    /// </summary>
    public DateOnly? DefaultOccurrence(PlannerEntryData entry) => entry.IsRecurring ? Latest(entry) ?? Next(entry) : entry.Date;
    /// <summary>
    /// Determines edit/activity state from list progress, recurrence cutoffs or an appointment's
    /// London-based ending instant.
    /// </summary>
    public bool Active(PlannerEntryData entry, DateOnly? date)
    {
        // Permanent lists reactivate whenever an unfinished item exists; unlike one-off lists,
        // completion does not freeze their definition.
        if (entry.Type == "P") return entry.Items.Count == 0 || entry.Items.Any(i => !i.IsChecked);
        if (entry.Type == "A")
        {
            if (date is null) return false;
            if (Times(entry, date.Value).Start is null && (entry.IsAllDay || entry.Dates.Any(d => d.Date == date && d.OverrideTime))) return now.UtcDateTime < ToUtc(date.Value.AddDays(1), TimeOnly.MinValue);
            var times = Times(entry, date.Value);
            if (times.Start is null || times.End is null) return false;
            var start = ParseTime(times.Start); var end = ParseTime(times.End);
            // An earlier end clock means the next day. Compare actual UTC instants so overnight
            // appointments and clock changes expire correctly.
            var endDate = end < start ? date.Value.AddDays(1) : date.Value;
            return now.UtcDateTime < ToUtc(endDate, end);
        }
        // A newer started occurrence or a completion cutoff retires earlier recurring work. Future
        // occurrences retain independent activity state.
        if (entry.IsRecurring && entry.IsScheduled)
            return date is not null && Occurs(entry, date.Value) && !(date < Latest(entry)) && !(date <= entry.CompletedThroughDate);
        return entry.CompletedAtUtc is null;
    }
    /// <summary>
    /// Determines completion using the reusable occurrence cutoff, permanent-list checklist or one-
    /// off completion timestamp.
    /// </summary>
    public bool Completed(PlannerEntryData entry, DateOnly? date) => entry.IsRecurring && entry.IsScheduled
        ? date is not null && date <= entry.CompletedThroughDate : entry.Type == "P" ? !Active(entry, date) : entry.CompletedAtUtc is not null;
    /// <summary>
    /// Parses the two clock formats accepted by entry contracts and rejects invalid values
    /// consistently.
    /// </summary>
    public static TimeOnly ParseTime(string value)
    {
        if (!TimeOnly.TryParseExact(value, ["HH:mm", "HH:mm:ss"], CultureInfo.InvariantCulture, DateTimeStyles.None, out var time))
            throw new ArgumentException("Enter a valid time.");
        return time;
    }
    /// <summary>
    /// Converts a London appointment time to UTC, advancing spring-gap times by an hour and using
    /// standard time for autumn ambiguity.
    /// </summary>
    public static DateTime ToUtc(DateOnly date, TimeOnly time)
    {
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        // Recurring appointments in the spring clock gap move forward one hour.
        if (Zone.IsInvalidTime(local)) local = local.AddHours(1);
        return TimeZoneInfo.ConvertTimeToUtc(local, Zone);
    }
}
