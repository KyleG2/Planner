// Planner App/Infrastructure/WorkoutNavigation.cs
// Shared strength/cardio return navigation. Only known local source pages can become Back links.

using Microsoft.AspNetCore.Mvc;

namespace Planner_App.Infrastructure;

/// <summary>
/// Resolves workout source pages without accepting external redirects or unrelated local routes.
/// </summary>
public static class WorkoutNavigation
{
    /// <summary>
    /// Retains the source query string for supported pages, otherwise uses the supplied history URL.
    /// </summary>
    public static string ReturnUrl(IUrlHelper url, string? candidate, string fallback)
    {
        if (!url.IsLocalUrl(candidate)) return fallback;
        return Path(candidate!) is "/plans/day" or "/workouts/previous" or "/workouts/log"
            or "/cardio/previous" or "/cardio/log" ? candidate! : fallback;
    }

    /// <summary>
    /// Names the destination so the Back link explains where it will return.
    /// </summary>
    public static string Label(string destination) => Path(destination) switch
    {
        "/plans/day" => "Day Plan",
        "/workouts/log" => "Log a workout",
        "/cardio/log" => "Log cardio",
        _ => "Training history & progress"
    };

    /// <summary>
    /// Compares the whole route while ignoring the query, fragment, case and trailing slash.
    /// </summary>
    private static string Path(string destination) =>
        destination.Split('?', '#')[0].TrimEnd('/').ToLowerInvariant();
}
