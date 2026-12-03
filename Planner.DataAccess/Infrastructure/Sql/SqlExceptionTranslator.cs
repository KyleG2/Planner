// Planner.DataAccess/Infrastructure/Sql/SqlExceptionTranslator.cs
// SQL-number translation into PlannerDataException categories. Repositories use this at their
// boundary so business services and HTTP error handling do not depend on SqlException details.

using Microsoft.Data.SqlClient;
using Planner.DataAccess.Exceptions;

namespace Planner.DataAccess.Infrastructure.Sql;

/// <summary>
/// Translates SQL Server and Planning procedure error numbers into the stable
/// error categories exposed by the data-access layer.
/// </summary>
internal static class SqlExceptionTranslator
{
    /// <summary>
    /// Wraps a SQL Server exception in the provider-independent exception
    /// exposed by the data-access layer.
    /// </summary>
    /// <param name="exception">The SQL Server exception to translate.</param>
    /// <returns>
    /// A data-access exception containing the mapped error category and original
    /// SQL error number.
    /// </returns>
    /// <exception cref="ArgumentNullException">
    /// <paramref name="exception"/> is <see langword="null"/>.
    /// </exception>
    internal static PlannerDataException Translate(SqlException exception)
    {
        ArgumentNullException.ThrowIfNull(exception);

        var error = exception.Number switch
        {
            51001 => PlannerDataError.Busy,
            51012 => PlannerDataError.CycleDetected,
            51200 or 51301 => PlannerDataError.StaleState,
            51201 => PlannerDataError.InvalidRequest,
            51300 => PlannerDataError.InvalidSchedule,
            51302 => PlannerDataError.HolidayWorkdayConflict,
            51303 => PlannerDataError.NotFound,
            51500 => PlannerDataError.InvalidWorkout,
            51501 => PlannerDataError.StaleState,
            51502 => PlannerDataError.WorkoutLocked,
            51503 => PlannerDataError.NotFound,
            51600 => PlannerDataError.InvalidEntry,
            51601 => PlannerDataError.StaleState,
            51602 => PlannerDataError.EntryLocked,
            51603 or 51703 => PlannerDataError.NotFound,
            51700 => PlannerDataError.InvalidRequest,
            51701 => PlannerDataError.StaleState,
            51800 => PlannerDataError.InvalidRequest,
            51801 => PlannerDataError.StaleState,
            51803 => PlannerDataError.NotFound,

            51005 or 51101 or 51102 or 51103 or 51104 or 51108 or 51114 or 51115
                => PlannerDataError.NotFound,

            51007 or 51008 or 51009 or 51010 or 51011
                => PlannerDataError.InvalidParent,

            51109 or 51111 or 51116
                => PlannerDataError.InvalidOrder,

            51100 or 51105 or 51106 or 51107 or 51110 or 51112 or 51113 or 51117
                => PlannerDataError.InvalidRequest,

            2601 or 2627 => PlannerDataError.Conflict,
            547 => PlannerDataError.ConstraintViolation,
            -2 => PlannerDataError.Timeout,
            _ => PlannerDataError.Unexpected
        };

        return new PlannerDataException(
            error,
            exception.Number,
            "The database operation could not be completed.",
            exception);
    }
}
