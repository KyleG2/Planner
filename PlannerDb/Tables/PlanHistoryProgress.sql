-- Retained known outcomes are independent of source-definition deletion.
CREATE TABLE [Planning].[PlanHistoryProgress](
[OwnerId] UNIQUEIDENTIFIER NOT NULL DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
[Kind] CHAR(1) NOT NULL,[Id] INT NOT NULL,[Origin] DATE NOT NULL,[PathHash] BINARY(32) NOT NULL,[Path] NVARCHAR(800) NOT NULL,
[IsCompleted] BIT NOT NULL,[CompletedAtUtc] DATETIME2(3) NULL,
CONSTRAINT [PK_PlanHistoryProgress] PRIMARY KEY([OwnerId],[Kind],[Id],[Origin],[PathHash])
);
