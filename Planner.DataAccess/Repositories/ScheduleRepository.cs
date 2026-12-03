// Planner.DataAccess/Repositories/ScheduleRepository.cs
// SQL persistence boundary for schedule operations. Called by business services; public Planning
// procedures own transactions, ownership checks and database invariants.

using System.Data;
using Microsoft.Data.SqlClient;
using Planner.DataAccess.Abstractions;
using Planner.DataAccess.Abstractions.Repositories;
using Planner.DataAccess.Contracts.Schedule;
using Planner.DataAccess.Infrastructure.Sql;

namespace Planner.DataAccess.Repositories;

/// <summary>
/// Reads calendar state and applies versioned edits or validated shared bank-holiday imports through
/// public SQL procedures.
/// </summary>
public sealed class ScheduleRepository(IPlannerConnectionFactory connectionFactory) : IScheduleRepository
{
    /// <summary>
    /// Reads calendar settings, day overrides, holidays and routine rules/date overrides for the
    /// requested range.
    /// </summary>
    public async Task<ScheduleData> GetAsync(DateOnly start, DateOnly end, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, "Planning.GetScheduleData", 30);
            command.Parameters.Add("@Start", SqlDbType.Date).Value = start.ToDateTime(TimeOnly.MinValue);
            command.Parameters.Add("@End", SqlDbType.Date).Value = end.ToDateTime(TimeOnly.MinValue);
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken)) throw new InvalidOperationException("Planner settings have not been seeded. Publish the database including its post-deployment script.");
            var settings = new PlannerSettingsData(reader.GetBoolean(0), reader.GetString(1), reader.GetByte(2),
                (byte[])reader[3], reader.IsDBNull(4) ? null : DateTime.SpecifyKind(reader.GetDateTime(4), DateTimeKind.Utc),
                reader.IsDBNull(5) ? null : reader.GetInt32(5));
            await reader.RequireNextResultAsync(cancellationToken);
            var days = await reader.ReadRowsAsync(r => new CalendarDayData(DateOnly.FromDateTime(r.GetDateTime(0)), r.GetBoolean(1), r.IsDBNull(2) ? null : r.GetBoolean(2)), cancellationToken);
            await reader.RequireNextResultAsync(cancellationToken);
            var holidays = await reader.ReadRowsAsync(r => new BankHolidayData(DateOnly.FromDateTime(r.GetDateTime(0)), r.GetString(1)), cancellationToken);
            await reader.RequireNextResultAsync(cancellationToken);
            var routines = await reader.ReadRowsAsync(r => new ScheduledRoutineData(r.GetInt32(0), r.GetString(1), r.GetString(2),
                DateTime.SpecifyKind(r.GetDateTime(3), DateTimeKind.Utc), r.IsDBNull(4) ? null : DateTime.SpecifyKind(r.GetDateTime(4), DateTimeKind.Utc),
                r.IsDBNull(5) ? null : r.GetString(5), r.IsDBNull(6) ? null : r.GetByte(6), r.IsDBNull(7) ? null : r.GetString(7), r.GetInt32(8), IntervalEvery: r.IsDBNull(9) ? null : r.GetInt32(9),
                IntervalUnit: r.IsDBNull(10) ? null : r.GetString(10), IntervalStartDate: r.IsDBNull(11) ? null : DateOnly.FromDateTime(r.GetDateTime(11)), ScheduleOptions:r.IsDBNull(12)?null:r.GetString(12), RuleFrom:r.IsDBNull(13)?null:DateOnly.FromDateTime(r.GetDateTime(13))), cancellationToken);
            await reader.RequireNextResultAsync(cancellationToken);
            var dates = await reader.ReadRowsAsync(r => new RoutineDateData(r.GetInt32(0), DateOnly.FromDateTime(r.GetDateTime(1)), r.GetBoolean(2),r.GetBoolean(3),r.IsDBNull(4)?null:r.GetString(4)), cancellationToken);
            return new ScheduleData(settings, days, holidays, routines, dates);
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }

    /// <summary>
    /// Sends the versioned edit and typed nullable date selections to the atomic calendar procedure.
    /// </summary>
    public async Task EditAsync(ScheduleEditData edit, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, "Planning.ApplyScheduleEdit", 30);
            command.AddNVarChar("@Action", 30, edit.Action);
            command.Parameters.Add("@ExpectedVersion", SqlDbType.Binary, 8).Value = edit.ExpectedVersion;
            // The nullable selection column is meaningful: null restores the base rule, rather than
            // being equivalent to an explicit exclusion.
            var dates = new DataTable();
            dates.Columns.Add("Date", typeof(DateTime)); dates.Columns.Add("Selected", typeof(bool));
            foreach (var date in edit.Dates) dates.Rows.Add(date.Date.ToDateTime(TimeOnly.MinValue), (object?)date.Selected ?? DBNull.Value);
            command.Parameters.Add(new SqlParameter("@Dates", SqlDbType.Structured) { TypeName = "Planning.CalendarDateChanges", Value = dates });
            command.Parameters.Add("@Kind", SqlDbType.Char, 1).Value = (object?)edit.Kind ?? DBNull.Value;
            command.AddNullableInt("@RoutineId", edit.RoutineId);
            command.AddNullableInt("@IntervalEvery", edit.IntervalEvery);
            command.Parameters.Add("@IntervalUnit", SqlDbType.Char, 1).Value = (object?)edit.IntervalUnit ?? DBNull.Value;
            command.Parameters.Add("@IntervalStartDate", SqlDbType.Date).Value = (object?)edit.IntervalStartDate?.ToDateTime(TimeOnly.MinValue) ?? DBNull.Value;
            command.Parameters.Add("@WeekdayMask", SqlDbType.TinyInt).Value = (object?)edit.WeekdayMask ?? DBNull.Value;
            command.Parameters.Add("@WeekdayMode", SqlDbType.Char, 1).Value = (object?)edit.WeekdayMode ?? DBNull.Value;
            command.Parameters.Add("@BankHolidaysAreDaysOff", SqlDbType.Bit).Value = (object?)edit.BankHolidaysAreDaysOff ?? DBNull.Value;
            command.AddNullableNVarChar("@BankHolidayRegion", 30, edit.BankHolidayRegion);
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }

    /// <summary>
    /// Supplies validated regional rows as a typed table for the shared cache replacement procedure.
    /// </summary>
    public async Task ReplaceBankHolidaysAsync(IReadOnlyList<BankHolidayImportData> holidays, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await connectionFactory.OpenConnectionAsync(cancellationToken);
            using var command = SqlCommandFactory.CreateStoredProcedure(connection, "Planning.ReplaceBankHolidays", 30);
            var rows = new DataTable();
            rows.Columns.Add("Region", typeof(string)); rows.Columns.Add("Date", typeof(DateTime)); rows.Columns.Add("Name", typeof(string));
            foreach (var holiday in holidays) rows.Rows.Add(holiday.Region, holiday.Date.ToDateTime(TimeOnly.MinValue), holiday.Name);
            command.Parameters.Add(new SqlParameter("@Holidays", SqlDbType.Structured) { TypeName = "Planning.BankHolidayList", Value = rows });
            await command.ExecuteNonQueryAsync(cancellationToken);
        }
        catch (SqlException exception) { throw SqlExceptionTranslator.Translate(exception); }
    }
}
