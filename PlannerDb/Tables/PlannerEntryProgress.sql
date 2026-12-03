CREATE TABLE [Planning].[PlannerEntryProgress]
(
    [CompletedAtUtc] DATETIME2(3) NULL,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryProgress_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [EntryId] INT NOT NULL,
    [Date] DATE NOT NULL,
    [ItemId] UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT [PK_PlannerEntryProgress] PRIMARY KEY ([EntryId],[Date],[ItemId]),
    CONSTRAINT [FK_PlannerEntryProgress_Item] FOREIGN KEY ([OwnerId],[EntryId],[ItemId]) REFERENCES [Planning].[PlannerEntryItems] ([OwnerId],[EntryId],[Id]) ON DELETE CASCADE
);
