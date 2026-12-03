CREATE TABLE [Planning].[HabitRecords]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_HabitRecords_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [BookId] UNIQUEIDENTIFIER NOT NULL,
    [HabitId] UNIQUEIDENTIFIER NOT NULL,
    [Date] DATE NOT NULL,
    [Value] NVARCHAR(16) NULL,
    -- Tracks the last evaluated result/rule, separately from a user's override.
    [AutoState] NVARCHAR(80) NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_HabitRecords] PRIMARY KEY ([BookId],[HabitId],[Date]),
    CONSTRAINT [FK_HabitRecords_Book] FOREIGN KEY ([OwnerId],[BookId]) REFERENCES [Planning].[HabitBooks]([OwnerId],[Id]) ON DELETE CASCADE
);
