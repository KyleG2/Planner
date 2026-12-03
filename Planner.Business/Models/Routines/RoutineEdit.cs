// Planner.Business/Models/Routines/RoutineEdit.cs
// Business-layer shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

namespace Planner.Business.Models.Routines;

/// <summary>One immediate edit. ItemId is a placement ID within the selected parent.</summary>
public sealed record RoutineEdit(
    string Action,
    string ExpectedVersion,
    int? ParentContainerId = null,
    int? ItemId = null,
    string? Kind = null,
    string? Value = null,
    int? Position = null,
    int? SourceId = null,
    int[]? Order = null,
    decimal? Weight = null,
    int? Sets = null,
    int? RestAfterSets = null);
