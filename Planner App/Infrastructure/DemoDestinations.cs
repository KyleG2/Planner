namespace Planner_App.Infrastructure;

/// <summary>Public demo links resolve only to explicitly supported local pages.</summary>
public static class DemoDestinations
{
    public sealed record Destination(string Key, string Path, string Label);

    private static readonly Dictionary<string, Destination> Destinations = new(StringComparer.Ordinal)
    {
        ["day"] = new("day", "/Plans/Day", "Day Plan"),
        ["schedule"] = new("schedule", "/Schedule", "schedule"),
        ["routines"] = new("routines", "/Routines/Search", "routines"),
        ["todos"] = new("todos", "/Todos/Search", "to-dos"),
        ["habits"] = new("habits", "/Habits/Log", "habit tracker"),
        ["workouts"] = new("workouts", "/Workouts/Log?kind=strength", "workouts"),
        ["print"] = new("print", "/Print/Day", "print preview"),
        ["guide"] = new("guide", "/Demo/Guide", "guide")
    };

    public static bool TryFind(string? key, out Destination destination)
    {
        if (key is not null && Destinations.TryGetValue(key, out var found)) { destination = found; return true; }
        destination = Destinations["day"];
        return false;
    }

    public static Destination Resolve(string? key) => TryFind(key, out var destination) ? destination : Destinations["day"];
}
