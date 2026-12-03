/* A row opts a routine into recurrence. W/H selects an effective day type.
   WeekdayMode O means intersection, A means union. A weekday-only rule has no
   mode: its weekday mask alone determines recurrence. */
CREATE TABLE [Planning].[RoutineSchedules]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineSchedules_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [RoutineId] INT NOT NULL CONSTRAINT [PK_RoutineSchedules] PRIMARY KEY,
    [DayKind] CHAR(1) NULL,
    [WeekdayMask] TINYINT NULL,
    [WeekdayMode] CHAR(1) NULL,
    [IntervalEvery] INT NULL,
    [IntervalUnit] CHAR(1) NULL,
    [IntervalStartDate] DATE NULL,
    CONSTRAINT [FK_RoutineSchedules_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_RoutineSchedules_Kind] CHECK ([DayKind] IS NULL OR [DayKind] IN ('W', 'H')),
    CONSTRAINT [CK_RoutineSchedules_Days] CHECK ([WeekdayMask] IS NULL OR [WeekdayMask] BETWEEN 1 AND 127),
    CONSTRAINT [CK_RoutineSchedules_NotEmpty] CHECK ([DayKind] IS NOT NULL OR [WeekdayMask] IS NOT NULL OR [IntervalEvery] IS NOT NULL),
    CONSTRAINT [CK_RoutineSchedules_Interval] CHECK
    (
        ([IntervalEvery] IS NULL AND [IntervalUnit] IS NULL AND [IntervalStartDate] IS NULL)
        OR ([IntervalEvery] IS NOT NULL AND [IntervalEvery] BETWEEN 1 AND 999 AND [IntervalUnit] IS NOT NULL AND [IntervalUnit] IN ('D','W','M','Y')
            AND [IntervalStartDate] IS NOT NULL AND [IntervalStartDate] >= '19000101'
            AND [DayKind] IS NULL AND [WeekdayMask] IS NULL AND [WeekdayMode] IS NULL)
    ),
    CONSTRAINT [CK_RoutineSchedules_Mode] CHECK
    (
        ([DayKind] IS NOT NULL AND [WeekdayMask] IS NOT NULL AND [WeekdayMode] IS NOT NULL AND [WeekdayMode] IN ('O', 'A'))
        OR (([DayKind] IS NULL OR [WeekdayMask] IS NULL) AND [WeekdayMode] IS NULL)
    )
);
