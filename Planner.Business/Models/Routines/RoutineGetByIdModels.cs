// Planner.Business/Models/Routines/RoutineGetByIdModels.cs
// Business-layer shapes for routines. These projections carry display/request state across their
// layer boundary rather than representing database tables.

using System;
using System.Collections.Generic;
using System.Text;

namespace Planner.Business.Models.Routines;

/// <summary>
/// Root-level ordered placement targeting exactly one container, step or independent routine
/// reference.
/// </summary>
public sealed record RoutineItem(
    int Id,
    int ParentRoutineId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered placement inside an owned container; the placement ID differs from the target content ID.
/// </summary>
public sealed record ContainerItem(
    int Id,
    int ParentContainerId,
    int? ContainerId,
    string? ContainerName,
    int? ReferencedRoutineId,
    string? ReferencedRoutineName,
    string? ReferencedRoutineTypeCode,
    int? StepId,
    string? StepText,
    int Position,
    DateTime? ReferencedRoutineCreatedOnUtc,
    DateTime? ReferencedRoutineModifiedOnUtc);

/// <summary>
/// Ordered gym-routine exercise prescription with weight, set count and rest duration in seconds.
/// </summary>
public sealed record GymItem(
    int Id,
    int RoutineId,
    string Exercise,
    decimal Weight,
    int Sets,
    int RestAfterSets,
    int Position);

/// <summary>
/// Routine header, flat placement collections and concurrency version used to assemble a full details
/// view.
/// </summary>
public sealed record RoutineGetByIdModel(
    RoutineSummary Routine,
    IReadOnlyList<RoutineItem> RoutineItems,
    IReadOnlyList<ContainerItem> ContainerItems,
    IReadOnlyList<GymItem> GymItems,
    string Version);