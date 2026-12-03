// Planner.Business/Models/Routines/RoutineSummary.cs
// Business-layer shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

// File: RoutineSummary.cs
// Purpose: Defines business-layer model for routine summaries.
// Used by the routine-search use case and other callers of the business layer.

namespace Planner.Business.Models.Routines;

/// <summary>
/// Represents the routine information useful to callers of the business layer.
/// </summary>
public sealed record RoutineSummary(
    int Id,
    string Name,
    string TypeCode,
    DateTime CreatedOnUtc,
    DateTime? ModifiedOnUtc);
