/* Read one coherent snapshot. Expand recurring rules in the business layer only
   for the requested visible range, instead of materialising future dates. */
CREATE PROCEDURE [Planning].[GetScheduleData]
    @Start DATE,
    @End DATE
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @Start IS NULL OR @End IS NULL OR @End < @Start OR DATEDIFF(DAY, @Start, @End) > 73
        THROW 51300, 'Request at most 74 calendar days including overnight carryover.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        SELECT [s].[BankHolidaysAreDaysOff], [s].[BankHolidayRegion], [s].[WorkWeekMask], [s].[Version],
            (SELECT [LastSuccessUtc] FROM [Planning].[BankHolidaySync] WHERE [Id] = 1) AS [BankHolidaysLastUpdatedUtc],
            (SELECT MAX(YEAR([Date])) FROM [Planning].[BankHolidays] WHERE [Region] = [s].[BankHolidayRegion]) AS [BankHolidayThroughYear]
        FROM [Planning].[PlannerSettings] AS [s] WHERE [s].[Id] = 1;

        SELECT [Date], [ManualHoliday], [WorkdayOverride]
        FROM [Planning].[CalendarDayOverrides] WHERE [Date] BETWEEN @Start AND @End ORDER BY [Date];

        SELECT [b].[Date], [b].[Name]
        FROM [Planning].[BankHolidays] AS [b]
        JOIN [Planning].[PlannerSettings] AS [s] ON [s].[BankHolidayRegion] = [b].[Region]
        WHERE [b].[Date] BETWEEN @Start AND @End ORDER BY [b].[Date];

        SELECT [r].[Id], [r].[Name], [t].[Code] AS [TypeCode], [r].[CreatedOn], [r].[ModifiedOn],
            [rs].[DayKind], [rs].[WeekdayMask], [rs].[WeekdayMode],
            (SELECT COUNT(*) FROM [Planning].[RoutineDateOverrides] AS [d] WHERE [d].[RoutineId] = [r].[Id] AND [d].[IsIncluded] = 1) AS [ManualDateCount], [rs].[IntervalEvery], [rs].[IntervalUnit], [rs].[IntervalStartDate], [r].[ScheduleOptions], [r].[RuleFrom]
        FROM [Planning].[Routines] AS [r]
        JOIN [Planning].[RoutineTypes] AS [t] ON [t].[Id] = [r].[TypeId]
        LEFT JOIN [Planning].[RoutineSchedules] AS [rs] ON [rs].[RoutineId] = [r].[Id]
        WHERE [rs].[RoutineId] IS NOT NULL OR EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] AS [d] WHERE [d].[RoutineId] = [r].[Id])
        ORDER BY [r].[Name], [r].[Id];

        SELECT [RoutineId], [Date], [IsIncluded], [OverrideTime], CONVERT(CHAR(5),[Time],108) FROM [Planning].[RoutineDateOverrides]
        WHERE [Date] BETWEEN @Start AND @End ORDER BY [Date], [RoutineId];
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
