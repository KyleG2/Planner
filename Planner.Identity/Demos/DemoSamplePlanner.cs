// Synthetic portfolio content, generated in the demo's planning time zone. The server serializes
// this bounded manifest for one transactional SQL import; browsers never supply seed documents.
using System.Globalization;
using System.Text.Json;

namespace Planner.Identity.Demos;

/// <summary>Popular planning examples with relative dates, independent identifiers and UTC logs.</summary>
public sealed record DemoSamplePlanner(string Version, DateOnly Today, string TimeZoneId, DateTimeOffset CreatedAtUtc,
    IReadOnlyList<DemoSeedRoutine> Routines, IReadOnlyList<DemoSeedEntry> Entries,
    IReadOnlyList<DemoSeedWorkout> Workouts, IReadOnlyList<DemoSeedCardio> Cardio,
    IReadOnlyList<DemoSeedHabitBook> HabitBooks, IReadOnlyList<DemoSeedOutcome> Outcomes)
{
    public const string CurrentVersion = "popular-v2";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Builds fresh content without copying a real account or creating future history.</summary>
    public static DemoSamplePlanner Create(DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(now, zone).DateTime);
        var month = new DateOnly(today.Year, today.Month, 1);
        var previousMonth = month.AddMonths(-1);
        var earliest = month.AddDays(-5) < today.AddDays(-14) ? month.AddDays(-5) : today.AddDays(-14);
        var created = At(earliest, 8, 0, zone);
        DemoSeedStep Step(string text) => new(text);
        DemoSeedStep Link(string key) => new(null, key);
        var exercises = new[] { "Goblet squat", "Dumbbell bench press", "Seated cable row", "Romanian deadlift", "Lateral raises" };
        var weights = new[] { 16m, 12m, 25m, 20m, 5m };
        var gym = exercises.Select((name, i) => new DemoSeedExercise(name, weights[i], 3, i == 4 ? 60 : 90)).ToArray();
        DemoSeedRoutine[] routines = [
            new("tidy", "Five-minute tidy", "Regular", null, null, false,
                [Step("Put away anything left on the desk"), Step("Clear the kitchen counter"), Step("Put laundry in the basket")], []),
            new("morning", "Morning reset", "Regular", 127, 450, false,
                [Step("Drink a glass of water"), Step("Get washed and dressed"), Step("Choose today's main priority"), Link("tidy")], []),
            new("evening", "Evening wind-down", "Regular", 127, 1260, false,
                [Link("tidy"), Step("Prepare tomorrow's clothes"), Step("Read for fifteen minutes"), Step("Put the phone away")], []),
            new("weekly", "Sunday reset", "Regular", 64, 960, false,
                [Step("Check the week ahead"), Step("Plan three evening meals"), Step("Check the shopping list"), Step("Choose time for exercise")], []),
            new("strength", "Full-body strength", "Gym", 21, 1050, true, [], gym)
        ];
        DateOnly Next(DayOfWeek day) => today.AddDays(((int)day - (int)today.DayOfWeek + 7) % 7);
        DemoSeedEntry[] entries = [
            new("haircut", "S", "Book a haircut", today, today, "12:00", null, false, true, null, null, []),
            new("birthday", "S", "Send a birthday card", today, today.AddDays(2), "12:30", null, false, true, null, null, []),
            new("walk", "T", "Take a twenty-minute walk", DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(created, zone).DateTime), null, "12:30", null, true, true, 127, null, []),
            new("coffee", "A", "Coffee with a friend", today, today.AddDays(1), "15:00", "16:00", false, true, null, "Local cafe", []),
            new("food-shop", "A", "Food shop", today, today, "18:30", "19:00", false, true, null, "Local supermarket", []),
            new("meal-prep", "R", "Weekly meal prep", today, null, "16:30", null, true, true, 64, null,
                Items("Choose three dinners", "Check the fridge and cupboards", "Write a shopping list", "Prepare tomorrow's lunch")),
            new("weekend", "O", "Weekend walk checklist", today, Next(DayOfWeek.Saturday), "10:00", null, false, true, null, null,
                Items("Choose a walking route", "Pack a water bottle", "Check the weather", "Charge the headphones")),
            new("shopping", "P", "Shopping list", today, null, null, null, false, false, null, null,
                [new("Oats", true), new("Eggs", true), new("Fruit"), new("Yoghurt"), new("Rice"), new("Vegetables"), new("Coffee")]),
            new("ideas", "P", "Weekend ideas", today, null, null, null, false, false, null, null,
                Items("Try a new recipe", "Visit a park", "Meet a friend for coffee", "Browse the local library"))
        ];
        var workouts = new[] { 12, 7, 2 }.Select((days, index) => new DemoSeedWorkout("strength", "Full-body strength",
            today.AddDays(-days), At(today.AddDays(-days), 17, 30, zone), At(today.AddDays(-days), 18, 15, zone),
            gym.Select((exercise, i) => new DemoSeedWorkoutItem(exercise.Name, exercise.RestSeconds,
                Enumerable.Range(1, 3).Select(set => new DemoSeedSet(set, set == 3 ? 8 + index : 10 + index,
                    Math.Max(1, weights[i] - 2 + index))).ToArray())).ToArray())).ToArray();
        DemoSeedCardio[] cardio = [
            new("Running", "Easy run", today.AddDays(-5), At(today.AddDays(-5), 18, 0, zone), 1500, 4m, "An easy pace around the park."),
            new("Walking", "Lunchtime walk", today.AddDays(-1), At(today.AddDays(-1), 12, 30, zone), 2100, 3.1m, "A longer route and some fresh air.")
        ];
        var workoutDates = workouts.Select(w => w.LocalDate).Concat(cardio.Select(c => c.LocalDate)).ToHashSet();
        var currentDates = Enumerable.Range(0, Math.Min(7, today.Day)).Select(i => today.AddDays(-i)).Order().ToArray();
        var previousDates = Enumerable.Range(1, 5).Select(i => month.AddDays(-i)).Order().ToArray();
        var dates = previousDates.Concat(currentDates).ToArray();
        bool Walked(DateOnly date) => date < today && date.DayNumber % 4 != 0;
        var books = new[] { Book(previousMonth, previousDates), Book(month, currentDates) };
        return new(CurrentVersion, today, zone.Id, created, routines, entries, workouts, cardio, books,
            dates.Select(d => new DemoSeedOutcome("walk", d, Walked(d))).ToArray());

        DemoSeedHabitBook Book(DateOnly bookMonth, DateOnly[] recordDates)
        {
            var water = Guid.NewGuid(); var pages = Guid.NewGuid(); var bedtime = Guid.NewGuid();
            var stretch = Guid.NewGuid(); var walk = Guid.NewGuid(); var workout = Guid.NewGuid(); var reading = Guid.NewGuid();
            DemoSeedHabit[] definitions = [
                new(water, "Water (glasses)", "number", bookMonth, []),
                new(pages, "Pages read", "number", bookMonth, []),
                new(bedtime, "Bedtime", "time", bookMonth, []),
                new(stretch, "Stretch", "success", bookMonth, []),
                new(walk, "Went for a walk", "success", bookMonth, [new("entry", EntryKey: "walk")]),
                new(workout, "Worked out", "success", bookMonth, [new("workout", WorkoutKind: "any")]),
                new(reading, "Read 15+ pages", "success", bookMonth, [new("number", HabitId: pages, Comparison: "over", Threshold: "14")])
            ];
            var records = new List<DemoSeedHabitRecord>();
            foreach (var date in recordDates)
            {
                var count = date == today ? 8 : new[] { 12, 20, 0, 18, 25, 10, 16 }[date.DayNumber % 7];
                records.Add(new(water, date, (date == today ? 3 : 5 + date.DayNumber % 4).ToString(CultureInfo.InvariantCulture)));
                records.Add(new(pages, date, count.ToString(CultureInfo.InvariantCulture)));
                if (date < today)
                {
                    records.Add(new(bedtime, date, date.DayNumber % 3 == 0 ? "23:10" : "22:30"));
                    records.Add(new(stretch, date, date.DayNumber % 3 == 0 ? "N" : "Y"));
                }
                records.Add(new(walk, date, Walked(date) ? "Y" : "N"));
                records.Add(new(workout, date, workoutDates.Contains(date) ? "Y" : "N"));
                records.Add(new(reading, date, count >= 15 ? "Y" : "N"));
            }
            return new(Guid.NewGuid(), bookMonth, "Daily habit tracker", definitions, records);
        }
    }

    /// <summary>Serializes only this server-authored seed contract.</summary>
    public string ToJson() => JsonSerializer.Serialize(this, Json);

    /// <summary>Converts local sample times using the date's actual UTC offset, including DST.</summary>
    private static DateTimeOffset At(DateOnly date, int hour, int minute, TimeZoneInfo zone)
    {
        var local = date.ToDateTime(new TimeOnly(hour, minute), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local)) local = local.AddHours(1);
        return new(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }

    private static DemoSeedListItem[] Items(params string[] text) => text.Select(s => new DemoSeedListItem(s)).ToArray();
}

/// <summary>Server-only seed routine, with ordered steps/references or exercise defaults.</summary>
public sealed record DemoSeedRoutine(string Key, string Name, string Type, int? WeekdayMask, int? StartMinutes,
    bool IncludeToday, IReadOnlyList<DemoSeedStep> Steps, IReadOnlyList<DemoSeedExercise> Exercises);
/// <summary>Either an owned text step or a link to another seed routine.</summary>
public sealed record DemoSeedStep(string? Text, string? ReferenceKey = null);
/// <summary>Exercise defaults in a reusable gym routine.</summary>
public sealed record DemoSeedExercise(string Name, decimal Weight, int Sets, int RestSeconds);
/// <summary>A task, appointment or list with its initial assignment and optional checklist.</summary>
public sealed record DemoSeedEntry(string Key, string Type, string Title, DateOnly CreatedDate, DateOnly? Date,
    string? Time, string? EndTime, bool IsRecurring, bool IsScheduled, int? WeekdayMask, string? Location, IReadOnlyList<DemoSeedListItem> Items);
/// <summary>One permanent or dated checklist item.</summary>
public sealed record DemoSeedListItem(string Text, bool IsChecked = false);
/// <summary>One completed strength workout snapshot.</summary>
public sealed record DemoSeedWorkout(string RoutineKey, string Title, DateOnly LocalDate, DateTimeOffset StartedAtUtc,
    DateTimeOffset FinishedAtUtc, IReadOnlyList<DemoSeedWorkoutItem> Items);
/// <summary>Exercise and actual sets in a saved workout.</summary>
public sealed record DemoSeedWorkoutItem(string Name, int RestSeconds, IReadOnlyList<DemoSeedSet> Sets);
/// <summary>Recorded repetitions and weight, deliberately illustrative rather than training advice.</summary>
public sealed record DemoSeedSet(int SetNumber, int Reps, decimal Weight);
/// <summary>Completed cardio activity with duration and distance.</summary>
public sealed record DemoSeedCardio(string Activity, string Title, DateOnly LocalDate, DateTimeOffset StartedAtUtc,
    int DurationSeconds, decimal DistanceKm, string Notes);
/// <summary>Independent monthly habit definitions and historical/current values.</summary>
public sealed record DemoSeedHabitBook(Guid Id, DateOnly Month, string Title, IReadOnlyList<DemoSeedHabit> Definitions,
    IReadOnlyList<DemoSeedHabitRecord> Records);
/// <summary>Definition shape consumed by the normal habit reader.</summary>
public sealed record DemoSeedHabit(Guid Id, string Title, string Kind, DateOnly EffectiveFrom, IReadOnlyList<DemoSeedDependency> Dependencies)
{
    public string Match => "all";
}
/// <summary>A normal habit condition; the SQL importer resolves temporary entry keys to owned IDs.</summary>
public sealed record DemoSeedDependency(string Kind, string? EntryKey = null, Guid? HabitId = null,
    string? Comparison = null, string? Threshold = null, string? WorkoutKind = null);
/// <summary>One dated habit value.</summary>
public sealed record DemoSeedHabitRecord(Guid HabitId, DateOnly Date, string Value);
/// <summary>Occurrence outcomes backing the linked walking habit.</summary>
public sealed record DemoSeedOutcome(string EntryKey, DateOnly Date, bool IsFulfilled);
