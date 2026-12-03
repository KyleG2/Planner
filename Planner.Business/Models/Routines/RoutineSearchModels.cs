// Planner.Business/Models/Routines/RoutineSearchModels.cs
// Business-layer shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

namespace Planner.Business.Models.Routines;

/// <summary>
/// Describes optional routine filters and a one-based page request.
/// </summary>
public sealed record RoutineSearchCriteria(
    string? Name,
    string? TypeCode,
    int PageNumber,
    int PageSize);

/// <summary>
/// Represents one page of matching routines and its pagination metadata.
/// </summary>
public sealed record RoutineSearchResult(
    IReadOnlyList<RoutineSummary> Items,
    int PageNumber,
    int PageSize,
    int TotalCount,
    int TotalPages);
