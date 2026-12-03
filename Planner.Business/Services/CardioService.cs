// Planner.Business/Services/CardioService.cs
// Validates cardio sessions, local start times and measured values before calling owner-scoped
// persistence. Called by the API and backed by Planner.DataAccess contracts and repositories.

using Planner.DataAccess.Contracts.Workouts;
using Planner.DataAccess.Repositories;

namespace Planner.Business.Services;

/// <summary>
/// Validates cardio sessions, local start times and measured values before calling owner-scoped
/// persistence.
/// </summary>
public sealed class CardioService(CardioRepository repository, TimeProvider clock)
{
    /// <summary>
    /// Loads a cardio session through the account-scoped procedure; a missing session returns null.
    /// </summary>
    public Task<CardioSession?> GetAsync(int id, CancellationToken token) => repository.ActionAsync("Get", id, null, null, null, null, null, null, null, token);
    /// <summary>
    /// Validates the optional activity filter and page before reading cardio history.
    /// </summary>
    public Task<CardioSearch> SearchAsync(string? activity, int? page, CancellationToken token)
    {
        if (activity?.Length > 75 || page is < 1) throw new ArgumentException("Choose a valid activity and page.");
        return repository.SearchAsync(string.IsNullOrWhiteSpace(activity) ? null : activity.Trim(), page, token);
    }
    /// <summary>
    /// Validates the creation token and activity and derives the session date in the supplied time
    /// zone.
    /// </summary>
    public Task<CardioSession?> CreateAsync(Guid creationToken, string activity, string timeZoneId, CancellationToken token)
    {
        if (creationToken == Guid.Empty) throw new ArgumentException("Reload before starting a session.");
        var zone = Zone(timeZoneId); activity = Text(activity, 75);
        var date = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        return repository.ActionAsync("Create", null, creationToken, activity, zone.Id, date, null, null, null, token);
    }
    /// <summary>
    /// Rejects locked sessions, validates local time and measurements, and submits the displayed
    /// version with normalized text.
    /// </summary>
    public async Task<CardioSession?> SaveAsync(int id, SaveCardio input, CancellationToken token)
    {
        var existing = await GetAsync(id, token) ?? throw new ArgumentException("This session was not found.");
        if (existing.IsLocked) throw new ArgumentException("This session is read-only after 24 hours.");
        // Reuse the strength-log clock conversion so overnight/daylight-saving interpretation stays
        // consistent; duration is supplied independently in seconds.
        var started = WorkoutService.WorkoutTimes(existing.LocalDate, existing.TimeZoneId, input.StartedTime, null).Start;
        if (started > clock.GetUtcNow().UtcDateTime.AddMinutes(5) || input.DurationSeconds is < 1 or > 86400 ||
            input.DistanceKm is < 0 or > 99999.999m || input.DistanceKm is decimal km && decimal.Round(km, 3) != km || input.Notes?.Length > 500)
            throw new ArgumentException("Use a valid start time, a duration up to 24 hours, and a distance up to 99999.999 km (three decimal places).");
        input = input with { Title = Text(input.Title, 150), Activity = Text(input.Activity, 75), Notes = input.Notes?.Trim() };
        return await repository.ActionAsync("Save", id, null, null, null, null, input, started, PlannerEntryService.Version(input.ExpectedVersion), token);
    }
    /// <summary>
    /// Decodes the displayed version and requests deletion without applying the ordinary edit-window
    /// restriction.
    /// </summary>
    public Task<CardioSession?> DeleteAsync(int id, string version, CancellationToken token)
        => repository.ActionAsync("Delete", id, null, null, null, null, null, null, PlannerEntryService.Version(version), token);
    /// <summary>
    /// Trims a required name and enforces the storage limit used by cardio titles and activity names.
    /// </summary>
    private static string Text(string? text, int max) => !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= max ? text.Trim() : throw new ArgumentException($"Enter a name of 1 to {max} characters.");
    /// <summary>
    /// Resolves a supported browser time-zone ID and converts lookup failures into input-validation
    /// errors.
    /// </summary>
    public static TimeZoneInfo Zone(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 100) throw new ArgumentException("Choose a valid time zone.");
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { throw new ArgumentException("That time zone is not supported."); }
    }
}
