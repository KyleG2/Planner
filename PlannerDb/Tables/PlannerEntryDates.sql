CREATE TABLE [Planning].[PlannerEntryDates]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryDates_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [EntryId] INT NOT NULL,
    [Date] DATE NOT NULL,
    [OverrideTime] BIT NOT NULL DEFAULT 0,
    [Time] TIME(0) NULL,
    [EndTime] TIME(0) NULL,
    [IsIncluded] BIT NOT NULL,
    CONSTRAINT [PK_PlannerEntryDates] PRIMARY KEY ([EntryId],[Date]),
    CONSTRAINT [FK_PlannerEntryDates_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE
);
