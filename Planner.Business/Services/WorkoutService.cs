// Planner.Business/Services/WorkoutService.cs
// Validates strength logs, edit deadlines, set values and local-to-UTC time conversion before
// persistence. Called by the API and backed by Planner.DataAccess contracts and repositories.

using System.Globalization;
using Planner.Business.Models.Workouts;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Workouts;

namespace Planner.Business.Services;

/// <summary>
/// Validates strength logs, edit deadlines, set values and local-to-UTC time conversion before
/// persistence.
/// </summary>
public sealed class WorkoutService(IWorkoutRepository repository, TimeProvider clock, IRoutineRepository routines)
{
    /// <summary>
    /// Validates the workout identity and displayed version before deletion, including logs beyond
    /// the edit window.
    /// </summary>
    public Task DeleteAsync(int id, string? expectedVersion, CancellationToken cancellationToken)
    {
        if (id < 1) throw new ArgumentException("Choose a valid workout.");
        byte[] version;
        try { version = Convert.FromBase64String(expectedVersion ?? ""); }
        catch (FormatException) { throw new ArgumentException("Reload this workout before deleting it."); }
        if (version.Length != 8) throw new ArgumentException("Reload this workout before deleting it.");
        return repository.DeleteAsync(id, version, cancellationToken);
    }
    /// <summary>
    /// Loads the account's exercise catalogue and gym-routine choices for the workout editor.
    /// </summary>
    public Task<WorkoutOptionsData> OptionsAsync(CancellationToken cancellationToken) => repository.GetOptionsAsync(cancellationToken);
    /// <summary>
    /// Normalizes the exercise name before SQL creates or resolves its reusable catalogue identity.
    /// </summary>
    public Task<int> CreateExerciseAsync(string? name, CancellationToken cancellationToken)
        => repository.CreateExerciseAsync(Text(name), cancellationToken);
    /// <summary>
    /// Validates retry-safe creation and at most one template source, deriving the workout date from
    /// the browser's time zone.
    /// </summary>
    public Task<CreatedWorkoutData> CreateAsync(CreateWorkout request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.CreationToken == Guid.Empty || request.SourceRoutineId is < 1 || request.SourceWorkoutId is < 1 ||
            request.SourceRoutineId is not null && request.SourceWorkoutId is not null) throw new ArgumentException("Choose one workout source.");
        var zone = Zone(request.TimeZoneId);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);
        return repository.CreateAsync(request.CreationToken, zone.Id, localDate, request.SourceRoutineId, request.SourceWorkoutId, cancellationToken);
    }
    /// <summary>
    /// Loads a workout and projects stored UTC instants into local clock fields and an elapsed
    /// duration.
    /// </summary>
    public async Task<WorkoutView> GetAsync(int id, CancellationToken cancellationToken)
    {
        if (id < 1) throw new ArgumentException("Choose a valid workout.");
        var workout = await repository.GetAsync(id, cancellationToken);
        var zone = Zone(workout.Header.TimeZoneId);
        return new WorkoutView(workout.Header, workout.Items,
            TimeZoneInfo.ConvertTimeFromUtc(workout.Header.StartedAtUtc, zone).ToString("HH:mm", CultureInfo.InvariantCulture),
            workout.Header.FinishedAtUtc is DateTime finish ? TimeZoneInfo.ConvertTimeFromUtc(finish, zone).ToString("HH:mm", CultureInfo.InvariantCulture) : null,
            workout.Header.FinishedAtUtc is DateTime end ? (end - workout.Header.StartedAtUtc).TotalMinutes : null);
    }
    /// <summary>
    /// Validates the complete snapshot, displayed version, deadline and local times before atomically
    /// saving draft or finalized content.
    /// </summary>
    public async Task<SavedWorkout> SaveAsync(int id, SaveWorkout request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (id < 1 || request.LinkedRoutineId is < 1) throw new ArgumentException("Choose a valid workout and routine.");
        byte[] version;
        try { version = Convert.FromBase64String(request.ExpectedVersion ?? ""); }
        catch (FormatException) { throw new ArgumentException("Reload this workout before editing."); }
        if (version.Length != 8) throw new ArgumentException("Reload this workout before editing.");
        var title = Text(request.Title);
        var items = ValidateItems(request.Items);
        // The deadline comes from server creation time, independently of editable local start/finish
        // fields. SQL enforces it again at write time.
        var existing = await repository.GetAsync(id, cancellationToken);
        if (existing.Header.IsLocked || clock.GetUtcNow().UtcDateTime >= existing.Header.LocksAtUtc) throw new WorkoutLockedException();
        var times = WorkoutTimes(existing.Header.LocalDate, existing.Header.TimeZoneId, request.StartedTime, request.FinishedTime);
        if (times.Start > clock.GetUtcNow().UtcDateTime.AddMinutes(5) || times.Finish > clock.GetUtcNow().UtcDateTime.AddMinutes(5))
            throw new ArgumentException("Start and finish times cannot be in the future. A finish earlier than the start means the following day.");
        if (request.Finalize && times.Finish is null) throw new ArgumentException("Set a finish time before finishing this workout.");
        var savedVersion = await repository.SaveAsync(id, new WorkoutSaveData(version, title, request.LinkedRoutineId, times.Start, times.Finish, request.Finalize, items), cancellationToken);
        return new SavedWorkout(savedVersion, times.Start, times.Finish);
    }
    /// <summary>
    /// Validates a title filter and page and returns previous workout summaries.
    /// </summary>
    public Task<WorkoutSearchData> SearchAsync(string? name, int page, CancellationToken cancellationToken)
    {
        if (page < 1 || name?.Length > 150) throw new ArgumentException("Choose a valid page and a search name up to 150 characters.");
        return repository.SearchAsync(name?.Trim(), page, cancellationToken);
    }
    /// <summary>
    /// Uses a gym routine's current distinct exercises as a selection across all workout sources,
    /// or accepts explicit exercise IDs. Historical routine membership does not expand the selection.
    /// </summary>
    public async Task<WorkoutHistoryData> HistoryAsync(int[]? exerciseIds, int? routineId, int? page, CancellationToken cancellationToken)
    {
        exerciseIds ??= [];
        if (page is < 1 || routineId is < 1 || exerciseIds.Length > 100 || exerciseIds.Any(id => id < 1) || exerciseIds.Distinct().Count() != exerciseIds.Length ||
            (routineId is null ? exerciseIds.Length == 0 : exerciseIds.Length > 0)) throw new ArgumentException("Choose one or more exercises, or an existing gym routine.");
        if (routineId is int selected)
        {
            var routine = await routines.GetByIdAsync(selected, cancellationToken);
            if (routine?.Routine.TypeCode != "Gym")
                throw new ArgumentException("This gym routine is no longer available. Its workouts remain in All previous workouts.");
            if (routine.GymItems.Count == 0) return new([], [], 0, 1, 10, 1);
            // The existing routine aggregate exposes catalogue names. Resolve those exact names
            // to their account-owned IDs; never infer membership from old workout associations.
            var catalogue = (await repository.GetOptionsAsync(cancellationToken)).Exercises;
            var names = routine.GymItems.Select(item => item.Exercise).Distinct(StringComparer.Ordinal).ToArray();
            var selectedExercises = catalogue.Where(exercise => names.Contains(exercise.Name, StringComparer.Ordinal)).ToArray();
            if (selectedExercises.Length != names.Length)
                throw new ArgumentException("The exercise catalogue changed while loading this routine. Reload and try again.");
            exerciseIds = selectedExercises.Select(exercise => exercise.Id).Distinct().ToArray();
        }
        // Passing no routine filter is deliberate: standalone and other-routine performances count.
        return await repository.HistoryAsync(exerciseIds, null, page, cancellationToken);
    }
    /// <summary>
    /// Validates stable exercise-entry IDs, one-to-five sets, numeric limits and shared weights while
    /// retaining blank draft sets as zeros.
    /// </summary>
    public static IReadOnlyList<WorkoutItemData> ValidateItems(List<WorkoutItemInput>? items)
    {
        if (items is null || items.Count > 100 || items.Any(i => i is null) || items.Select(i => i.Id).Distinct().Count() != items.Count)
            throw new ArgumentException("A workout can contain up to 100 distinct exercise entries.");
        var validated = new List<WorkoutItemData>();
        foreach (var item in items)
        {
            if (item.Id == Guid.Empty || item.ExerciseId < 1 || item.RestSeconds < 0 || item.Sets is not { Count: >= 1 and <= 5 } || item.Sets.Any(s => s is null))
                throw new ArgumentException("Choose an exercise and between one and five sets for each entry.");
            var sets = new List<WorkoutSetData>();
            foreach (var set in item.Sets)
            {
                // Blank draft sets are valid zeros. Finalization/expired-draft cleanup in SQL
                // removes unused trailing sets rather than deleting planned exercises during
                // autosave.
                var reps = set.Reps ?? 0; var weight = set.Weight ?? 0;
                if (reps is < 0 or > 100 || weight is < 0 or > 999999.99m || decimal.Round(weight, 2) != weight)
                    throw new ArgumentException("Reps must be whole numbers from 0 to 100. Weight must be 0 to 999999.99 kg with at most two decimal places.");
                sets.Add(new WorkoutSetData(sets.Count + 1, reps, weight));
            }
            if (!item.AllowDropsets && sets.Select(s => s.Weight).Distinct().Count() != 1) throw new ArgumentException("Enable per-set weights to use different weights in the same exercise.");
            validated.Add(new WorkoutItemData(item.Id, item.ExerciseId, "", validated.Count + 1, sets.Count, item.AllowDropsets, sets, item.RestSeconds));
        }
        return validated;
    }
    /// <summary>
    /// Resolves local clock times to UTC, treating an earlier finish as next day and rejecting
    /// nonexistent spring-change times.
    /// </summary>
    public static (DateTime Start, DateTime? Finish) WorkoutTimes(DateOnly date, string zoneId, string start, string? finish)
    {
        if (!TimeOnly.TryParseExact(start, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var startTime)) throw new ArgumentException("Enter a valid start time.");
        var zone = Zone(zoneId);
        // The workout retains its creation date and time zone. Resolve clock times to instants; UTC
        // subtraction later gives correct duration across clock changes.
        var startLocal = date.ToDateTime(startTime, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(startLocal)) throw new ArgumentException("That start time does not exist because the clocks change. Choose another time.");
        var started = TimeZoneInfo.ConvertTimeToUtc(startLocal, zone);
        if (string.IsNullOrEmpty(finish)) return (started, null);
        if (!TimeOnly.TryParseExact(finish, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var finishTime)) throw new ArgumentException("Enter a valid finish time.");
        // An earlier finish clock denotes the following day. ConvertTimeToUtc resolves an ambiguous
        // autumn clock to its standard-time occurrence.
        var finishLocal = (finishTime < startTime ? date.AddDays(1) : date).ToDateTime(finishTime, DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(finishLocal)) throw new ArgumentException("That finish time does not exist because the clocks change. Choose another time.");
        return (started, TimeZoneInfo.ConvertTimeToUtc(finishLocal, zone));
    }
    /// <summary>
    /// Normalizes a required workout or exercise name to the shared 150-character limit.
    /// </summary>
    private static string Text(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length > 150) throw new ArgumentException("Enter a name between 1 and 150 characters.");
        return text;
    }
    /// <summary>
    /// Resolves the workout's browser time zone or reports an unsupported/malformed time-zone
    /// identifier.
    /// </summary>
    private static TimeZoneInfo Zone(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 100) throw new ArgumentException("Choose a valid browser time zone.");
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception exception) when (exception is TimeZoneNotFoundException or InvalidTimeZoneException) { throw new ArgumentException("The browser time zone is not supported."); }
    }
}
