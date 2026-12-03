// Planner.DataAccess/Mappings/RoutineDataMapper.cs
// Procedure-specific routine result mapping used by RoutineRepository. Column names and result-set
// shapes must stay aligned with the public Planning query procedures.

using Microsoft.Data.SqlClient;
using Planner.DataAccess.Contracts.Routines;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Mappings;

/// <summary>
/// Maps the four result-set row shapes returned by Planning.GetRoutineById and
/// the summary rows returned by Planning.SearchRoutines.
/// </summary>
internal static class RoutineDataMapper
{
    /// <summary>
    /// Maps the current routine-summary row.
    /// </summary>
    /// <param name="reader">The data reader positioned on a routine-summary row.</param>
    /// <returns>The mapped routine summary.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> is <see langword="null"/>.
    /// </exception>
    internal static RoutineSummaryData MapSummary(SqlDataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        return new RoutineSummaryData(
            Id: reader.GetInt32(reader.GetOrdinal("Id")),
            Name: reader.GetString(reader.GetOrdinal("Name")),
            CreatedOnUtc: reader.ReadUtcDateTime("CreatedOn"),
            ModifiedOnUtc: reader.ReadNullableUtcDateTime("ModifiedOn"),
            TypeId: reader.GetInt32(reader.GetOrdinal("TypeId")),
            TypeCode: reader.GetString(reader.GetOrdinal("TypeCode")));
    }

    /// <summary>
    /// Maps the current top-level routine-item placement row.
    /// </summary>
    /// <param name="reader">The data reader positioned on a routine-item row.</param>
    /// <returns>The mapped routine-item placement.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> is <see langword="null"/>.
    /// </exception>
    internal static RoutineItemData MapRoutineItem(SqlDataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        return new RoutineItemData(
            RoutineItemId: reader.GetInt32(reader.GetOrdinal("Id")),
            ParentRoutineId: reader.GetInt32(
                reader.GetOrdinal("ParentRoutineId")),
            ContainerId: reader.ReadNullableInt32("ContainerId"),
            ContainerName: reader.ReadNullableString("ContainerName"),
            ReferencedRoutineId: reader.ReadNullableInt32(
                "ReferencedRoutineId"),
            ReferencedRoutineName: reader.ReadNullableString(
                "ReferencedRoutineName"),
            ReferencedRoutineTypeCode: reader.ReadNullableString(
                "ReferencedRoutineTypeCode"),
            StepId: reader.ReadNullableInt32("StepId"),
            StepText: reader.ReadNullableString("StepText"),
            Position: reader.GetInt32(reader.GetOrdinal("Position")),
            ReferencedRoutineCreatedOnUtc: reader.ReadNullableUtcDateTime("ReferencedRoutineCreatedOn"),
            ReferencedRoutineModifiedOnUtc: reader.ReadNullableUtcDateTime("ReferencedRoutineModifiedOn"));
    }

    /// <summary>
    /// Maps the current nested container-item placement row.
    /// </summary>
    /// <param name="reader">The data reader positioned on a container-item row.</param>
    /// <returns>The mapped container-item placement.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> is <see langword="null"/>.
    /// </exception>
    internal static ContainerItemData MapContainerItem(SqlDataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        return new ContainerItemData(
            ContainerItemId: reader.GetInt32(reader.GetOrdinal("Id")),
            ParentContainerId: reader.GetInt32(
                reader.GetOrdinal("ParentContainerId")),
            ContainerId: reader.ReadNullableInt32("ContainerId"),
            ContainerName: reader.ReadNullableString("ContainerName"),
            ReferencedRoutineId: reader.ReadNullableInt32(
                "ReferencedRoutineId"),
            ReferencedRoutineName: reader.ReadNullableString(
                "ReferencedRoutineName"),
            ReferencedRoutineTypeCode: reader.ReadNullableString(
                "ReferencedRoutineTypeCode"),
            StepId: reader.ReadNullableInt32("StepId"),
            StepText: reader.ReadNullableString("StepText"),
            Position: reader.GetInt32(reader.GetOrdinal("Position")),
            ReferencedRoutineCreatedOnUtc: reader.ReadNullableUtcDateTime("ReferencedRoutineCreatedOn"),
            ReferencedRoutineModifiedOnUtc: reader.ReadNullableUtcDateTime("ReferencedRoutineModifiedOn"));
    }

    /// <summary>
    /// Maps the current gym-routine item row.
    /// </summary>
    /// <param name="reader">The data reader positioned on a gym-item row.</param>
    /// <returns>The mapped gym-routine item.</returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="reader"/> is <see langword="null"/>.
    /// </exception>
    internal static GymRoutineItemData MapGymRoutineItem(SqlDataReader reader)
    {
        ArgumentNullException.ThrowIfNull(reader);

        return new GymRoutineItemData(
            Id: reader.GetInt32(reader.GetOrdinal("Id")),
            RoutineId: reader.GetInt32(reader.GetOrdinal("RoutineId")),
            Exercise: reader.GetString(reader.GetOrdinal("Exercise")),
            Weight: reader.GetDecimal(reader.GetOrdinal("Weight")),
            Sets: reader.GetInt32(reader.GetOrdinal("Sets")),
            RestAfterSets: reader.GetInt32(reader.GetOrdinal("RestAfterSets")),
            Position: reader.GetInt32(reader.GetOrdinal("Position")));
    }
}
