// Read-only MVC print boundary. Existing API clients supply owned projections; no write endpoints,
// scheduling rules, database migrations or external PDF service are introduced.
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Planner_App.Clients;
using Planner_App.Clients.Entries;
using Planner_App.Models.Printing;
using System.Globalization;
using System.Text.Json;

namespace Planner_App.Controllers;

/// <summary>Loads authenticated saved day/list snapshots for a dedicated print preview.</summary>
[Authorize, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class PrintController(PlannerJsonClient plans, PlannerEntryApiClient entries,
    ILogger<PrintController> logger) : Controller
{
    /// <summary>Reviews a week or explicitly ordered list selections before loading the saved batch.</summary>
    [HttpGet]
    public IActionResult Batch(string kind, DateOnly? date, string[]? pick, string? returnUrl)
    {
        if (!ModelState.IsValid || kind is not ("day" or "todo") || pick?.Length > 50) return BadRequest("Choose a valid print selection of up to 50 lists.");
        if (kind == "todo")
            return View("Preview", new PrintPreviewPage(kind, "Selected to-dos and lists",
                JsonSerializer.SerializeToElement(Array.Empty<JsonElement>()), BatchBack(returnUrl), Picks: pick));
        var selected = date ?? DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(DateTimeOffset.UtcNow, "Europe/London").DateTime);
        if (selected.Year < 1900 || selected > DateOnly.MaxValue.AddDays(-6)) return BadRequest("Choose a supported date.");
        // A fresh week defaults to Monday; an explicitly chosen start is retained on review/retry.
        if (date is null) selected = selected.AddDays(-(((int)selected.DayOfWeek + 6) % 7));
        return View(new PrintBatchPage(kind, selected, pick ?? [], BatchBack(returnUrl, "/Plans/Day")));
    }

    /// <summary>Loads every chosen snapshot with the current account; one failed read blocks the entire job.</summary>
    [HttpGet]
    public async Task<IActionResult> Prepare(string kind, DateOnly? date, string[]? pick, string? returnUrl, CancellationToken token)
    {
        var back = BatchBack(returnUrl, kind == "day" ? "/Plans/Day" : "/Todos/Search");
        var selectionUrl = "/Print/Batch?kind=" + Uri.EscapeDataString(kind ?? "") + "&date=" + date?.ToString("yyyy-MM-dd") + "&returnUrl=" + Uri.EscapeDataString(back);
        foreach (var key in pick ?? []) selectionUrl += "&pick=" + Uri.EscapeDataString(key);
        if (!ModelState.IsValid || kind is not ("day" or "todo")) return BadRequest("Choose a valid print selection.");
        try
        {
            var snapshots = new List<JsonElement>();
            if (kind == "day")
            {
                if (date is null || date.Value.Year < 1900 || date > DateOnly.MaxValue.AddDays(-6)) return BadRequest("Choose a supported week start.");
                for (var i = 0; i < 7; i++)
                {
                    var day = date.Value.AddDays(i);
                    var snapshot = await plans.SendAsync($"api/plans/day?date={day:yyyy-MM-dd}", null, token);
                    if (snapshot.TryGetProperty("historyStatus", out var status) && status.GetString() == "Unavailable")
                        return Unavailable(409, $"No captured history is available for {day:dd MMMM yyyy}. Change the week start to resolve this before printing.", selectionUrl);
                    snapshots.Add(snapshot);
                }
            }
            else
            {
                if (pick is not { Length: > 0 and <= 50 } || pick.Distinct().Count() != pick.Length)
                    return BadRequest("Choose 1–50 distinct list occurrences or templates.");
                var selections = new List<(int Id, DateOnly? Date, bool Template)>();
                foreach (var key in pick)
                {
                    var parts = key.Split('|');
                    DateOnly? occurrence = null;
                    if (parts.Length != 3 || !int.TryParse(parts[0], out var id) || id < 1 || parts[2] is not ("true" or "false"))
                        return BadRequest("A selected list is invalid. Review your selection.");
                    if (parts[1].Length > 0)
                    {
                        if (!DateOnly.TryParseExact(parts[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsed) || parsed.Year < 1900)
                            return BadRequest("A selected occurrence date is invalid.");
                        occurrence = parsed;
                    }
                    if (parts[2] == "true" && occurrence is not null) return BadRequest("A template cannot also have an occurrence date.");
                    selections.Add((id, occurrence, parts[2] == "true"));
                }
                var identities = new HashSet<string>();
                foreach (var item in selections)
                {
                    var snapshot = await entries.GetAsync($"/{item.Id}?date={item.Date:yyyy-MM-dd}&template={item.Template.ToString().ToLowerInvariant()}", token);
                    var entry = snapshot.GetProperty("entry");
                    if (entry.GetProperty("type").GetString() is not ("S" or "T" or "O" or "R" or "P")) return BadRequest("Select only to-dos and lists.");
                    if (item.Template && entry.GetProperty("type").GetString() != "R") return BadRequest("Only reusable lists have a separate template.");
                    // Resolving a default occurrence must not accidentally print it twice under two keys.
                    var identity = item.Id + "|" + (snapshot.TryGetProperty("occurrenceDate", out var occurrence) ? occurrence.ToString() : "") + "|" + item.Template;
                    if (!identities.Add(identity)) return Unavailable(409, "Two selections resolve to the same list occurrence. Remove one, or choose a different date/template.", selectionUrl);
                    if (snapshot.TryGetProperty("isArchived", out var archived) && archived.ValueKind == JsonValueKind.True)
                        return Unavailable(409, "A selected occurrence has no retained historical checkmarks. Remove it or explicitly select its current template before printing.", selectionUrl);
                    snapshots.Add(snapshot);
                }
            }
            return View("Preview", new PrintPreviewPage(kind, kind == "day" ? "Week of Day Plans" : "Selected to-dos and lists",
                JsonSerializer.SerializeToElement(snapshots), back, selectionUrl));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex, selectionUrl); }
    }

    /// <summary>Accepts only planner source pages as batch return destinations.</summary>
    private string BatchBack(string? value, string fallback = "/Todos/Search")
    {
        var path = value?.Split('?', '#')[0];
        return Url.IsLocalUrl(value) && (path is "/Plans/Day" or "/Todos/Search" ||
            path?.StartsWith("/Todos/Details/", StringComparison.OrdinalIgnoreCase) == true && int.TryParse(path[15..], out var id) && id > 0) ? value! : fallback;
    }

    /// <summary>Prints the requested planning date, retaining a validated Day Plan return context.</summary>
    [HttpGet]
    public async Task<IActionResult> Day(DateOnly? date, string? returnUrl, CancellationToken token)
    {
        if (!ModelState.IsValid) return BadRequest("Choose a valid planning date.");
        try
        {
            var snapshot = await plans.SendAsync($"api/plans/day?date={date:yyyy-MM-dd}", null, token);
            if (snapshot.TryGetProperty("historyStatus", out var status) && status.GetString() == "Unavailable")
                return Unavailable(409, "No captured history is available for this day. A historical printout cannot be reconstructed from current plans.",
                    Back(returnUrl, "/Plans/Day", "/Plans/Day"));
            var selected = snapshot.GetProperty("date").GetString();
            return View("Preview", new PrintPreviewPage("day", "Day Plan", snapshot,
                Back(returnUrl, "/Plans/Day", "/Plans/Day?date=" + selected)));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex, Back(returnUrl, "/Plans/Day", "/Plans/Day")); }
    }

    /// <summary>Prints the API's exact occurrence/template items, including retained completion state.</summary>
    [HttpGet]
    public async Task<IActionResult> Todo(int id, DateOnly? date, bool template, string? returnUrl, CancellationToken token)
    {
        if (!ModelState.IsValid || id < 1) return BadRequest("Choose a valid to-do and date.");
        try
        {
            var snapshot = await entries.GetAsync($"/{id}?date={date:yyyy-MM-dd}&template={template.ToString().ToLowerInvariant()}", token);
            var entry = snapshot.GetProperty("entry");
            if (entry.GetProperty("type").GetString() is not ("S" or "T" or "O" or "R" or "P"))
                return BadRequest("Print cards are available for to-dos and lists.");
            var path = "/Todos/Details/" + id;
            var fallback = path + $"?date={date:yyyy-MM-dd}&template={template.ToString().ToLowerInvariant()}";
            return View("Preview", new PrintPreviewPage("todo", entry.GetProperty("title").GetString() ?? "To-do", snapshot,
                Back(returnUrl, path, fallback)));
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { return Failure(ex, Back(returnUrl, "/Todos/Details/" + id, "/Todos/Details/" + id)); }
    }

    /// <summary>Preserves only the matching local source page; arbitrary/external destinations are rejected.</summary>
    private string Back(string? value, string sourcePath, string fallback) =>
        Url.IsLocalUrl(value) && string.Equals(value!.Split('?', '#')[0], sourcePath, StringComparison.OrdinalIgnoreCase) ? value : fallback;

    /// <summary>Returns a status-preserving failure without rendering stale printable content.</summary>
    private IActionResult Failure(Exception ex, string back)
    {
        logger.LogWarning(ex, "Print snapshot could not be loaded");
        var status = ex is HttpRequestException { StatusCode: { } code } ? (int)code : 503;
        return Unavailable(status, status == 401 ? "Your sign-in has expired. Sign in again to load a fresh preview."
            : ex is HttpRequestException { StatusCode: not null } ? ex.Message
            : "The saved content could not be loaded. Return to the planner and try again.", back);
    }

    /// <summary>Renders a usable error page, with no print button or private snapshot data.</summary>
    private IActionResult Unavailable(int status, string message, string back)
    {
        Response.StatusCode = status;
        return View("Unavailable", new PrintFailurePage(message, back, status == 401));
    }
}
