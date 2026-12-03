/* Every edit checks a shared version, so multi-month selection and settings
   cannot silently overwrite one another. All dates are UK local dates. */
CREATE PROCEDURE [Planning].[ApplyScheduleEdit]
    @Action NVARCHAR(30),
    @ExpectedVersion BINARY(8),
    @Dates [Planning].[CalendarDateChanges] READONLY,
    @Kind CHAR(1) = NULL,
    @RoutineId INT = NULL,
    @WeekdayMask TINYINT = NULL,
    @WeekdayMode CHAR(1) = NULL,
    @BankHolidaysAreDaysOff BIT = NULL,
    @BankHolidayRegion NVARCHAR(30) = NULL,
    @IntervalEvery INT = NULL,
    @IntervalUnit CHAR(1) = NULL,
    @IntervalStartDate DATE = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @CurrentVersion BINARY(8), @UseBankHolidays BIT, @Region NVARCHAR(30);
        SELECT @CurrentVersion = [Version], @UseBankHolidays = [BankHolidaysAreDaysOff], @Region = [BankHolidayRegion]
        FROM [Planning].[PlannerSettings] WHERE [Id] = 1;
        IF @ExpectedVersion IS NULL OR @CurrentVersion IS NULL OR @ExpectedVersion <> @CurrentVersion
            THROW 51301, 'The schedule has changed. Reload before saving.', 1;
        IF @Action IS NULL OR @Action NOT IN (N'Settings', N'WorkWeek', N'Days', N'Rule', N'RemoveRoutine', N'RoutineDates')
            THROW 51300, 'Unknown schedule action.', 1;

        DECLARE @Today DATE = CONVERT(DATE, SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
        DECLARE @LatestDate DATE = EOMONTH(@Today, 24);
        IF EXISTS (SELECT 1 FROM @Dates WHERE [Date] < '19000101' OR [Date] > @LatestDate OR ([Date] < @Today AND (@Action <> N'RoutineDates' OR Selected = 1)))
            THROW 51300, 'Select dates from today through the end of the month in 24 months.', 1;

        IF @Action = N'Settings'
        BEGIN
            IF @BankHolidaysAreDaysOff IS NULL OR @BankHolidayRegion IS NULL OR @BankHolidayRegion NOT IN (N'england-and-wales', N'scotland', N'northern-ireland')
                THROW 51300, 'Choose a valid bank holiday region and preference.', 1;
            UPDATE [Planning].[PlannerSettings]
            SET [BankHolidaysAreDaysOff] = @BankHolidaysAreDaysOff, [BankHolidayRegion] = @BankHolidayRegion WHERE [Id] = 1;
        END
        ELSE IF @Action = N'WorkWeek'
        BEGIN
            IF @WeekdayMask IS NULL OR @WeekdayMask > 127 THROW 51300, 'Choose valid weekdays.', 1;
            UPDATE [Planning].[PlannerSettings] SET [WorkWeekMask] = @WeekdayMask WHERE [Id] = 1;
        END
        ELSE IF @Action = N'Days'
        BEGIN
            IF @Kind IS NULL OR @Kind NOT IN ('W', 'H') THROW 51300, 'Choose workdays or holidays.', 1;
            IF @Kind = 'H' AND EXISTS (SELECT 1 FROM @Dates WHERE [Selected] IS NULL)
                THROW 51300, 'Choose whether each date is a holiday.', 1;
            -- A manual workday may never override an effective holiday.
            IF @Kind = 'W' AND EXISTS
            (
                SELECT 1 FROM @Dates AS [d]
                LEFT JOIN [Planning].[CalendarDayOverrides] AS [o] ON [o].[Date] = [d].[Date]
                LEFT JOIN [Planning].[BankHolidays] AS [b] ON [b].[Date] = [d].[Date] AND [b].[Region] = @Region
                WHERE [d].[Selected] = 1 AND ([o].[ManualHoliday] = 1 OR (@UseBankHolidays = 1 AND [b].[Date] IS NOT NULL))
            ) THROW 51302, 'A holiday cannot also be a workday. Remove the holiday first.', 1;

            INSERT INTO [Planning].[CalendarDayOverrides] ([Date])
            SELECT [d].[Date] FROM @Dates AS [d] WHERE NOT EXISTS (SELECT 1 FROM [Planning].[CalendarDayOverrides] AS [o] WHERE [o].[Date] = [d].[Date]);
            IF @Kind = 'H'
                UPDATE [o] SET [ManualHoliday] = [d].[Selected],
                    [WorkdayOverride] = CASE WHEN [d].[Selected] = 1 THEN NULL ELSE [o].[WorkdayOverride] END
                FROM [Planning].[CalendarDayOverrides] AS [o] JOIN @Dates AS [d] ON [d].[Date] = [o].[Date];
            ELSE
                UPDATE [o] SET [WorkdayOverride] = [d].[Selected]
                FROM [Planning].[CalendarDayOverrides] AS [o] JOIN @Dates AS [d] ON [d].[Date] = [o].[Date];
            DELETE FROM [Planning].[CalendarDayOverrides] WHERE [ManualHoliday] = 0 AND [WorkdayOverride] IS NULL;
        END
        ELSE
        BEGIN
            IF @RoutineId IS NULL OR NOT EXISTS (SELECT 1 FROM [Planning].[Routines] WHERE [Id] = @RoutineId)
                THROW 51303, 'The routine no longer exists.', 1;
            IF @Action = N'Rule'
            BEGIN
                IF @IntervalEvery IS NOT NULL OR @IntervalUnit IS NOT NULL OR @IntervalStartDate IS NOT NULL
                BEGIN
                    IF @IntervalEvery IS NULL OR @IntervalEvery NOT BETWEEN 1 AND 999 OR @IntervalUnit IS NULL OR @IntervalUnit NOT IN ('D','W','M','Y')
                        OR @IntervalStartDate IS NULL OR @IntervalStartDate < '19000101' OR @IntervalStartDate > @LatestDate
                        OR @Kind IS NOT NULL OR @WeekdayMask IS NOT NULL OR @WeekdayMode IS NOT NULL
                        THROW 51300, 'Choose an interval, unit and starting date without weekday or day-category rules.', 1;
                    IF @IntervalStartDate < @Today AND NOT EXISTS
                        (SELECT 1 FROM [Planning].[RoutineSchedules] WHERE [RoutineId] = @RoutineId AND [IntervalStartDate] = @IntervalStartDate)
                        THROW 51300, 'A new interval must start today or later.', 1;
                END
                ELSE
                BEGIN
                    IF @Kind IS NOT NULL AND @Kind NOT IN ('W', 'H') THROW 51300, 'Choose a valid day type.', 1;
                    IF @WeekdayMask IS NOT NULL AND (@WeekdayMask = 0 OR @WeekdayMask > 127) THROW 51300, 'Choose valid weekdays.', 1;
                    IF @Kind IS NULL AND @WeekdayMask IS NULL THROW 51300, 'Choose a day type or at least one weekday.', 1;
                    IF @Kind IS NOT NULL AND @WeekdayMask IS NOT NULL
                    BEGIN
                        IF @WeekdayMode IS NULL OR @WeekdayMode NOT IN ('O', 'A') THROW 51300, 'Choose Only on or In addition to.', 1;
                    END
                    ELSE IF @WeekdayMode IS NOT NULL THROW 51300, 'A match mode requires both a day type and weekdays.', 1;
                END
                UPDATE [Planning].[RoutineSchedules] SET [DayKind] = @Kind, [WeekdayMask] = @WeekdayMask, [WeekdayMode] = @WeekdayMode,
                    [IntervalEvery] = @IntervalEvery, [IntervalUnit] = @IntervalUnit, [IntervalStartDate] = @IntervalStartDate WHERE [RoutineId] = @RoutineId;
                IF @@ROWCOUNT = 0 INSERT INTO [Planning].[RoutineSchedules]
                    ([RoutineId], [DayKind], [WeekdayMask], [WeekdayMode], [IntervalEvery], [IntervalUnit], [IntervalStartDate])
                    VALUES (@RoutineId, @Kind, @WeekdayMask, @WeekdayMode, @IntervalEvery, @IntervalUnit, @IntervalStartDate);
            END
            ELSE IF @Action = N'RemoveRoutine'
            BEGIN
                DELETE FROM [Planning].[RoutineDateOverrides] WHERE [RoutineId] = @RoutineId;
                DELETE FROM [Planning].[RoutineSchedules] WHERE [RoutineId] = @RoutineId;
            END
            ELSE IF @Action = N'RoutineDates'
            BEGIN
                DELETE [o] FROM [Planning].[RoutineDateOverrides] AS [o] JOIN @Dates AS [d] ON [d].[Date] = [o].[Date]
                WHERE [o].[RoutineId] = @RoutineId AND [d].[Selected] IS NULL;
                UPDATE [o] SET [IsIncluded]=[d].[Selected] FROM [Planning].[RoutineDateOverrides] AS [o]
                JOIN @Dates AS [d] ON [d].[Date]=[o].[Date] WHERE [o].[RoutineId]=@RoutineId AND [d].[Selected] IS NOT NULL;
                INSERT INTO [Planning].[RoutineDateOverrides] ([RoutineId], [Date], [IsIncluded])
                SELECT @RoutineId,[d].[Date],[d].[Selected] FROM @Dates [d] WHERE [d].[Selected] IS NOT NULL
                    AND ([d].[Selected] = 1 OR EXISTS (SELECT 1 FROM [Planning].[RoutineSchedules] WHERE [RoutineId] = @RoutineId))
                    AND NOT EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] o WHERE o.RoutineId=@RoutineId AND o.[Date]=d.[Date]);
            END;
        END;
        -- Touch once for every command, including removals and sparse exceptions.
        UPDATE [Planning].[PlannerSettings] SET [WorkWeekMask] = [WorkWeekMask] WHERE [Id] = 1;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
