// Planner.Business/Models/Entries/PlannerEntryModels.cs
// Business-layer shapes for entries. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using Planner.DataAccess.Contracts.Entries;

namespace Planner.Business.Models.Entries;

/// <summary>
/// London-based planning dates and the Base64 calendar version needed when submitting an entry
/// change.
/// </summary>
public sealed record EntryContext(DateOnly Today, DateOnly MaxDate, string CalendarVersion, IReadOnlyList<DateOnly>? Holidays=null, IReadOnlyList<DateOnly>? Workdays=null);
/// <summary>
/// Definition save request with a creation token for retry safety and entry and calendar versions for
/// stale-write rejection.
/// </summary>
public sealed class SaveEntry
{
    public Guid CreationToken { get; set; }
    public string? ExpectedVersion { get; set; }
    public string CalendarVersion { get; set; } = "";
    public EntryDefinition Definition { get; set; } = new();
}
/// <summary>
/// Requested completion, attendance, reuse, date override or deletion, with the versions displayed by
/// the client.
/// </summary>
public sealed class EntryAction
{
    public string Action { get; set; } = "";
    public string ExpectedVersion { get; set; } = "";
    public string CalendarVersion { get; set; } = "";
    public DateOnly? Date { get; set; }
    public Guid? ItemId { get; set; }
    public bool? Selected { get; set; }
}
/// <summary>
/// Dated or template entry projection with the displayed checklist, upcoming occurrence and edit-lock
/// state.
/// </summary>
public sealed record EntryView(PlannerEntryData Entry, EntryContext Context, DateOnly? OccurrenceDate, DateOnly? NextDate,
    bool IsActive, bool IsLocked, bool IsArchived, bool IsTemplate, IReadOnlyList<EntryItemData> Items);
/// <summary>
/// Search-card projection of an entry's current occurrence, activity state and navigation metadata.
/// </summary>
public sealed record EntryCard(int Id, string Title, string Type, DateOnly? Date, string? Time, DateTime ModifiedOnUtc, bool IsActive, bool IsScheduled, string Version, bool IsRecurring, bool IsAllDay);
/// <summary>
/// Paginated entry cards plus the calendar context needed by the search and management UI.
/// </summary>
public sealed record EntrySearch(IReadOnlyList<EntryCard> Items, int TotalCount, int PageNumber, int TotalPages, EntryContext Context);
/// <summary>
/// Entry occurrence shown on a calendar day; its origin date can precede the displayed date for a
/// multi-day list.
/// </summary>
public sealed record CalendarEntry(int Id, string Title, string Type, DateOnly Date, string? Time, string? EndTime,
    bool IsActive, bool IsCompleted, string? Location, string? Attendees, string Version, bool IsRecurring, bool IsAllDay, bool IsAttended = false, DateOnly? OriginDate = null);
/// <summary>
/// Calendar entry projections and the shared context required for subsequent edits.
/// </summary>
public sealed record CalendarEntries(IReadOnlyList<CalendarEntry> Items, EntryContext Context,
    IReadOnlyList<HiddenCalendarEntry>? HiddenItems = null);
/// <summary>
/// Explicitly hidden recurring occurrence kept discoverable in day management even when its section
/// is empty. Restoration uses the displayed entry/calendar versions and the existing Date command.
/// </summary>
public sealed record HiddenCalendarEntry(int Id, string Title, string Type, DateOnly Date, string Version, bool CanRestore);
/// <summary>
/// Signals that an inactive or completed entry occurrence cannot accept further progress changes.
/// </summary>
public sealed class EntryLockedException : Exception
{
    /// <summary>
    /// Creates the exception describing the domain lock so the API can report a read-only operation.
    /// </summary>
    public EntryLockedException() : base("This occurrence is inactive and locked. Reusable list templates can still be edited for future occurrences.") { }
}
