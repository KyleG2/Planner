-- Retained owner-scoped planning records; source deletion never cascades into history.
CREATE TABLE [Planning].[PermanentListDates]
(
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[EntryId] INT NOT NULL,[Date] DATE NOT NULL,[Time] TIME(0) NULL,[OverrideTime] BIT NOT NULL DEFAULT 1,CONSTRAINT [PK_PermanentListDates] PRIMARY KEY ([OwnerId],[EntryId],[Date])
);
