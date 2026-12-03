// Planner.DataAccess/Infrastructure/Sql/SqlCommandExtensions.cs
// Typed stored-procedure parameter helpers shared by repositories. Keeps optional values, sizes and
// structured parameters consistent at the ADO.NET boundary.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Contracts.Common;

namespace Planner.DataAccess.Infrastructure.Sql;

/// <summary>
/// Adds the explicitly typed parameters shared by the Planning procedures.
/// </summary>
internal static class SqlCommandExtensions
{
    /// <summary>
    /// Adds a required Unicode string parameter with an explicit maximum length.
    /// </summary>
    /// <param name="command">The command receiving the parameter.</param>
    /// <param name="parameterName">The stored-procedure parameter name.</param>
    /// <param name="size">The declared SQL <c>NVARCHAR</c> length.</param>
    /// <param name="value">The non-null parameter value.</param>
    /// <returns>The newly added parameter.</returns>
    internal static SqlParameter AddNVarChar(
        this SqlCommand command,
        string parameterName,
        int size,
        string value)
    {
        ArgumentNullException.ThrowIfNull(value);

        return command.AddNullableNVarChar(
            parameterName,
            size,
            value);
    }

    /// <summary>
    /// Adds an optional Unicode string parameter with an explicit maximum length,
    /// converting a C# <see langword="null"/> to SQL <c>NULL</c>.
    /// </summary>
    /// <param name="command">The command receiving the parameter.</param>
    /// <param name="parameterName">The stored-procedure parameter name.</param>
    /// <param name="size">The declared SQL <c>NVARCHAR</c> length.</param>
    /// <param name="value">The string value, or <see langword="null"/>.</param>
    /// <returns>The newly added parameter.</returns>
    internal static SqlParameter AddNullableNVarChar(
        this SqlCommand command,
        string parameterName,
        int size,
        string? value)
    {
        var parameter = command.Parameters.Add(
            parameterName,
            SqlDbType.NVarChar,
            size);

        parameter.Value = value is null ? DBNull.Value : value;
        return parameter;
    }

    /// <summary>
    /// Adds a required exact decimal parameter with explicit precision and scale.
    /// </summary>
    /// <param name="command">The command receiving the parameter.</param>
    /// <param name="parameterName">The stored-procedure parameter name.</param>
    /// <param name="precision">The total number of supported decimal digits.</param>
    /// <param name="scale">The number of supported digits after the decimal point.</param>
    /// <param name="value">The exact decimal value.</param>
    /// <returns>The newly added parameter.</returns>
    internal static SqlParameter AddDecimal(
        this SqlCommand command,
        string parameterName,
        byte precision,
        byte scale,
        decimal value)
    {
        var parameter = command.Parameters.Add(parameterName, SqlDbType.Decimal);
        parameter.Precision = precision;
        parameter.Scale = scale;
        parameter.Value = value;

        return parameter;
    }

    /// <summary>
    /// Adds an integer parameter, converting a nullable C# value to SQL
    /// <see cref="DBNull.Value"/> when necessary.
    /// </summary>
    /// <param name="command">The command receiving the parameter.</param>
    /// <param name="parameterName">The stored-procedure parameter name.</param>
    /// <param name="value">The integer value, or <see langword="null"/>.</param>
    internal static void AddNullableInt(
        this SqlCommand command,
        string parameterName,
        int? value)
    {
        var parameter = command.Parameters.Add(parameterName, SqlDbType.Int);
        parameter.Value = value.HasValue ? value.Value : DBNull.Value;
    }

    /// <summary>
    /// Adds both mutually exclusive parent parameters required by general-item
    /// procedures, assigning SQL null to the unused parent kind.
    /// </summary>
    /// <param name="command">The command receiving the parameters.</param>
    /// <param name="parent">The routine or container parent.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="parent"/> is <see langword="null"/>.
    /// </exception>
    internal static void AddParentParameters(
        this SqlCommand command,
        GeneralItemParent parent)
    {
        ArgumentNullException.ThrowIfNull(parent);

        var routineId = parent is GeneralItemParent.Routine routine
            ? routine.RoutineId
            : (int?)null;

        var containerId = parent is GeneralItemParent.Container container
            ? container.ContainerId
            : (int?)null;

        command.AddNullableInt("@ParentRoutineId", routineId);
        command.AddNullableInt("@ParentContainerId", containerId);
    }

    /// <summary>
    /// Adds both mutually exclusive placement parameters used to identify an
    /// existing top-level or nested routine-reference link.
    /// </summary>
    /// <param name="command">The command receiving the parameters.</param>
    /// <param name="placement">The top-level or nested reference placement.</param>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="placement"/> is <see langword="null"/>.
    /// </exception>
    internal static void AddRoutineReferencePlacementParameters(
        this SqlCommand command,
        RoutineReferencePlacement placement)
    {
        ArgumentNullException.ThrowIfNull(placement);

        var routineItemId =
            placement is RoutineReferencePlacement.TopLevel topLevel
                ? topLevel.RoutineItemId
                : (int?)null;

        var containerItemId =
            placement is RoutineReferencePlacement.Nested nested
                ? nested.ContainerItemId
                : (int?)null;

        command.AddNullableInt("@RoutineItemId", routineItemId);
        command.AddNullableInt("@ContainerItemId", containerItemId);
    }
}
