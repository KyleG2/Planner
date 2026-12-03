/* Only exceptional dates are stored. NULL work override means use the weekly
   pattern. One date row and this check prevent contradictory manual states.
   Effective bank holidays also take priority when evaluating the calendar. */
CREATE TABLE [Planning].[CalendarDayOverrides]
(
    CONSTRAINT [PK_CalendarDayOverrides] PRIMARY KEY ([OwnerId],[Date]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_CalendarDayOverrides_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Date] DATE NOT NULL ,
    [ManualHoliday] BIT NOT NULL CONSTRAINT [DF_CalendarDayOverrides_Holiday] DEFAULT (0),
    [WorkdayOverride] BIT NULL,
    CONSTRAINT [CK_CalendarDayOverrides_Exclusive] CHECK ([ManualHoliday] = 0 OR [WorkdayOverride] IS NULL OR [WorkdayOverride] = 0)
);
