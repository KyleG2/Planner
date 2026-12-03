CREATE TABLE [Planning].[PlannerEntryItems]
(
    CONSTRAINT [UQ_PlannerEntryItems_Owner_1] UNIQUE ([OwnerId],[EntryId],[Id]),
    [CompletedAtUtc] DATETIME2(3) NULL,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerEntryItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [EntryId] INT NOT NULL,
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [Text] NVARCHAR(300) NOT NULL,
    [Position] INT NOT NULL,
    -- Used by one-off, permanent and unassigned reusable lists only.
    [IsChecked] BIT NOT NULL CONSTRAINT [DF_PlannerEntryItems_Checked] DEFAULT 0,
    CONSTRAINT [PK_PlannerEntryItems] PRIMARY KEY ([EntryId],[Id]),
    CONSTRAINT [UQ_PlannerEntryItems_Position] UNIQUE ([EntryId],[Position]),
    CONSTRAINT [FK_PlannerEntryItems_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries] ([OwnerId],[Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_PlannerEntryItems_Position] CHECK ([Position]>0),
    CONSTRAINT [CK_PlannerEntryItems_Text] CHECK (LEN(LTRIM(RTRIM([Text])))>0)
);
