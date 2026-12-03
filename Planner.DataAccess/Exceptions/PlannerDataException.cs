// Planner.DataAccess/Exceptions/PlannerDataException.cs
// Provider-independent database failure categories. DAL SQL translation produces these errors; the
// API maps them to validation, conflict, locked or unavailable responses.

namespace Planner.DataAccess.Exceptions;

/// <summary>
/// Categories understood outside the SQL implementation. Higher layers should
/// not need to know SQL Server error numbers.
/// </summary>
public enum PlannerDataError
{
    InvalidEntry,
    EntryLocked,
    /// <summary>The requested persisted resource does not exist.</summary>
    NotFound,

    /// <summary>The request violates an operation-specific input rule.</summary>
    InvalidRequest,

    /// <summary>The schedule options or date range are invalid.</summary>
    InvalidSchedule,

    /// <summary>An explicit workday would overlap an effective holiday.</summary>
    HolidayWorkdayConflict,

    /// <summary>Workout data is invalid.</summary>
    InvalidWorkout,

    /// <summary>The 24-hour workout editing window has ended.</summary>
    WorkoutLocked,

    /// <summary>The supplied routine or container cannot act as the parent.</summary>
    InvalidParent,

    /// <summary>The requested placement would introduce a graph cycle.</summary>
    CycleDetected,

    /// <summary>The supplied sibling order is incomplete or otherwise invalid.</summary>
    InvalidOrder,

    /// <summary>The operation conflicts with existing persisted state.</summary>
    Conflict,

    /// <summary>The routine changed after the editor loaded it.</summary>
    StaleState,

    /// <summary>The planning graph is temporarily busy and may be retried.</summary>
    Busy,

    /// <summary>A database integrity constraint rejected the operation.</summary>
    ConstraintViolation,

    /// <summary>The database operation exceeded its configured timeout.</summary>
    Timeout,

    /// <summary>The failure does not match a recognised data-access category.</summary>
    Unexpected
}

/// <summary>
/// Wraps a provider-specific database error in an application-facing category.
/// Keep the original exception for logging, but do not expose its message to users.
/// </summary>
public sealed class PlannerDataException : Exception
{
    /// <summary>
    /// Creates a translated data-access exception while retaining the provider
    /// exception for internal logging and diagnostics.
    /// </summary>
    /// <param name="error">The stable error category exposed to higher layers.</param>
    /// <param name="sqlErrorNumber">The original SQL Server error number.</param>
    /// <param name="message">A provider-independent description of the failure.</param>
    /// <param name="innerException">The original provider exception.</param>
    public PlannerDataException(
        PlannerDataError error,
        int sqlErrorNumber,
        string message,
        Exception? innerException = null)
        : base(message, innerException)
    {
        Error = error;
        SqlErrorNumber = sqlErrorNumber;
    }

    /// <summary>Gets the stable category describing the data-access failure.</summary>
    public PlannerDataError Error { get; }

    /// <summary>Gets the original SQL Server error number for diagnostics.</summary>
    public int SqlErrorNumber { get; }
}
