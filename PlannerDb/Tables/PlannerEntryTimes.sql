CREATE TABLE [Planning].[PlannerEntryTimes]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryTimes_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [EntryId] INT NOT NULL,
    [Weekday] TINYINT NOT NULL,
    [Start] TIME(0) NOT NULL,
    [End] TIME(0) NULL,
    CONSTRAINT [PK_PlannerEntryTimes] PRIMARY KEY ([EntryId],[Weekday]),
    CONSTRAINT [FK_PlannerEntryTimes_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_PlannerEntryTimes_Day] CHECK ([Weekday] BETWEEN 0 AND 6)
);
