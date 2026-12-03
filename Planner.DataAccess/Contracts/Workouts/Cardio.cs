// Planner.DataAccess/Contracts/Workouts/Cardio.cs
// Data-access contracts for workouts. Public Planning procedures and repositories exchange these
// shapes; they are snapshots/commands, not EF Core entities.

namespace Planner.DataAccess.Contracts.Workouts;

/// <summary>
/// Cardio log with stored local date/time zone, UTC timestamps, duration, distance and edit-
/// lock/version metadata.
/// </summary>
public sealed record CardioSession(int Id, string Activity, string Title, DateTime CreatedOnUtc, string TimeZoneId,
    DateOnly LocalDate, DateTime StartedAtUtc, int? DurationSeconds, decimal? DistanceKm, string? Notes,
    string Version, DateTime LocksAtUtc, DateTime ServerNowUtc)
{
    public bool IsLocked => ServerNowUtc >= LocksAtUtc;
}
/// <summary>
/// Paginated cardio sessions and activity choices used by the cardio history filter.
/// </summary>
public sealed record CardioSearch(IReadOnlyList<CardioSession> Items, IReadOnlyList<string> Activities, int TotalCount, int PageNumber, int TotalPages);
/// <summary>
/// Versioned cardio update using a local start clock time, duration in seconds and distance in
/// kilometres.
/// </summary>
public sealed record SaveCardio(string ExpectedVersion, string Title, string Activity, string StartedTime, int? DurationSeconds, decimal? DistanceKm, string? Notes);
