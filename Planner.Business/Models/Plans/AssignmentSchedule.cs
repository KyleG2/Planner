using Planner.Business.Services;

namespace Planner.Business.Models.Plans;

/// <summary>One explicit date may override the rule, including with an explicitly untimed occurrence.</summary>
public sealed record AssignmentDate(DateOnly Date, bool IsIncluded = true, string? Time = null, bool OverrideTime = false);
public sealed record AssignmentWeekTime(int Weekday, string? Start);

/// <summary>Editable schedule shared by routine occurrences, to-dos and permanent reminders.</summary>
public sealed class AssignmentSchedule
{
    public bool Repeat { get; set; }
    public string? DayKind { get; set; }
    public int? WeekdayMask { get; set; }
    public string? WeekdayMode { get; set; }
    public int? IntervalEvery { get; set; }
    public string? IntervalUnit { get; set; }
    public DateOnly? IntervalStartDate { get; set; }
    public bool SameTimeEveryDay { get; set; } = true;
    public string? Time { get; set; }
    public List<AssignmentWeekTime> Times { get; set; } = [];
    public List<AssignmentDate> Dates { get; set; } = [];
    public DateOnly? EffectiveFrom { get; set; }
    public DateOnly? OnlyOccurrence { get; set; }

    public void Validate(DateOnly today, DateOnly max)
    {
        if (Dates is null || Times is null || Dates.Count > 800 || Dates.Any(d => d is null || d.Date < today || d.Date > max)
            || Dates.Select(d => d.Date).Distinct().Count() != Dates.Count)
            throw new ArgumentException("Choose distinct dates within the planning calendar.");
        if (Times.Count > 7 || Times.Any(t => t is null || t.Weekday is < 0 or > 6) || Times.Select(t => t.Weekday).Distinct().Count() != Times.Count)
            throw new ArgumentException("Choose one time per weekday.");
        foreach (var time in Dates.Select(d => d.Time).Concat(Times.Select(t => t.Start)).Append(Time))
            if (time is not null) EntryRules.ParseTime(time);
        if (EffectiveFrom < today || EffectiveFrom > max || OnlyOccurrence < today || OnlyOccurrence > max)
            throw new ArgumentException("Choose a current or future effective date.");
        if (OnlyOccurrence is DateOnly occurrence && (Dates.Count != 1 || Dates[0].Date != occurrence))
            throw new ArgumentException("This occurrence changes only its selected date.");
        if (DayKind is not (null or "W" or "H") || WeekdayMask is < 1 or > 127 ||
            (DayKind != null && WeekdayMask != null ? WeekdayMode is not ("O" or "A") : WeekdayMode != null))
            throw new ArgumentException("Choose a valid weekday or category rule.");
        if (IntervalEvery.HasValue || IntervalUnit != null || IntervalStartDate.HasValue)
        {
            if (!Repeat || IntervalEvery is null or < 1 or > 999 || IntervalUnit is not ("D" or "W" or "M" or "Y") ||
                IntervalStartDate is null || IntervalStartDate > max || DayKind != null || WeekdayMask != null)
                throw new ArgumentException("Check the repeat interval and starting date.");
        }
        else if (Repeat != (DayKind != null || WeekdayMask != null))
            throw new ArgumentException("Choose weekdays or a day category for this repeat pattern.");
    }
}
public sealed record SaveAssignment(string Kind, int Id, string Version, string CalendarVersion, AssignmentSchedule Schedule);
public sealed record RenameSource(string Kind, int Id, string Version, string Title);
