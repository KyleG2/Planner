/* Sparse one-off inclusions/exclusions; there is no row for ordinary repeats. */
CREATE TABLE [Planning].[RoutineDateOverrides]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineDateOverrides_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [RoutineId] INT NOT NULL,
    [Date] DATE NOT NULL,
    [OverrideTime] BIT NOT NULL DEFAULT 0,
    [Time] TIME(0) NULL,
    [IsIncluded] BIT NOT NULL,
    CONSTRAINT [PK_RoutineDateOverrides] PRIMARY KEY ([RoutineId], [Date]),
    CONSTRAINT [FK_RoutineDateOverrides_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]) ON DELETE CASCADE
);
