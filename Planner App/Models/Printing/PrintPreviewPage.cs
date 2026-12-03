// Saved, owner-authorised print snapshot. Preview options never become planner writes.
using System.Text.Json;

namespace Planner_App.Models.Printing;

/// <summary>A fixed API projection and validated navigation context for browser printing.</summary>
public sealed record PrintPreviewPage(string Kind, string Title, JsonElement Snapshot, string BackUrl, string? SelectionUrl = null,
    string[]? Picks = null);

/// <summary>Read-only batch selection; ordered keys retain each exact occurrence or template.</summary>
public sealed record PrintBatchPage(string Kind, DateOnly Start, string[] Picks, string BackUrl);

/// <summary>A failed read keeps a useful return path and exposes no stale printable snapshot.</summary>
public sealed record PrintFailurePage(string Message, string BackUrl, bool SignIn = false);
