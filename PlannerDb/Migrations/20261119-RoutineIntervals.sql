/* Add routine intervals without changing existing weekday rules or explicit date overrides. */
IF COL_LENGTH(N'Planning.RoutineSchedules', N'IntervalEvery') IS NULL
    ALTER TABLE [Planning].[RoutineSchedules] ADD [IntervalEvery] INT NULL, [IntervalUnit] CHAR(1) NULL, [IntervalStartDate] DATE NULL;
GO
IF OBJECT_ID(N'Planning.CK_RoutineSchedules_NotEmpty', N'C') IS NOT NULL
    ALTER TABLE [Planning].[RoutineSchedules] DROP CONSTRAINT [CK_RoutineSchedules_NotEmpty];
GO
ALTER TABLE [Planning].[RoutineSchedules] WITH CHECK ADD CONSTRAINT [CK_RoutineSchedules_NotEmpty]
    CHECK ([DayKind] IS NOT NULL OR [WeekdayMask] IS NOT NULL OR [IntervalEvery] IS NOT NULL);
IF OBJECT_ID(N'Planning.CK_RoutineSchedules_Interval', N'C') IS NULL
    ALTER TABLE [Planning].[RoutineSchedules] WITH CHECK ADD CONSTRAINT [CK_RoutineSchedules_Interval] CHECK
    (([IntervalEvery] IS NULL AND [IntervalUnit] IS NULL AND [IntervalStartDate] IS NULL)
     OR ([IntervalEvery] IS NOT NULL AND [IntervalEvery] BETWEEN 1 AND 999 AND [IntervalUnit] IS NOT NULL AND [IntervalUnit] IN ('D','W','M','Y')
         AND [IntervalStartDate] IS NOT NULL AND [IntervalStartDate] >= '19000101'
         AND [DayKind] IS NULL AND [WeekdayMask] IS NULL AND [WeekdayMode] IS NULL));
GO

/* Repeating appointments share the same interval patterns as lists and tasks. */
IF OBJECT_ID(N'Planning.CK_PlannerEntries_Interval', N'C') IS NOT NULL
    ALTER TABLE [Planning].[PlannerEntries] DROP CONSTRAINT [CK_PlannerEntries_Interval];
GO
IF OBJECT_ID(N'Planning.PlannerEntries',N'U') IS NOT NULL
    ALTER TABLE [Planning].[PlannerEntries] WITH CHECK ADD CONSTRAINT [CK_PlannerEntries_Interval] CHECK
    (([IntervalEvery] IS NULL AND [IntervalUnit] IS NULL AND [IntervalStartDate] IS NULL)
     OR ([IntervalEvery] IS NOT NULL AND [IntervalEvery] BETWEEN 1 AND 999 AND [IntervalUnit] IS NOT NULL AND [IntervalUnit] IN ('D','W','M','Y')
         AND [IntervalStartDate] IS NOT NULL AND [Type] IN ('R','T','A') AND [IsRecurring]=1
         AND [DayKind] IS NULL AND [WeekdayMask] IS NULL AND [WeekdayMode] IS NULL));
GO
