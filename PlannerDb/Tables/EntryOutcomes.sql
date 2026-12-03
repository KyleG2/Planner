/* A small outcome per completed/attended occurrence survives checklist compaction. */
CREATE TABLE [Planning].[EntryOutcomes]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_EntryOutcomes_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [EntryId] INT NOT NULL,
    [Date] DATE NOT NULL,
    [IsFulfilled] BIT NOT NULL,
    CONSTRAINT [PK_EntryOutcomes] PRIMARY KEY ([EntryId],[Date]),
    CONSTRAINT [FK_EntryOutcomes_Entry] FOREIGN KEY ([OwnerId],[EntryId]) REFERENCES [Planning].[PlannerEntries]([OwnerId],[Id]) ON DELETE CASCADE
);
