CREATE TABLE [Planning].[PlanCompletions]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlanCompletions_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Kind] CHAR(1) NOT NULL,
    [Id] INT NOT NULL,
    [Origin] DATE NOT NULL,
    [Path] NVARCHAR(800) NOT NULL,
    [CompletedAtUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_PlanCompletions_At] DEFAULT SYSUTCDATETIME(),
    [Sequence] BIGINT IDENTITY NOT NULL,
    CONSTRAINT [PK_PlanCompletions] PRIMARY KEY ([Sequence]),
    CONSTRAINT [UQ_PlanCompletions_Item] UNIQUE NONCLUSTERED ([OwnerId],[Kind],[Id],[Origin],[Path]),
    CONSTRAINT [CK_PlanCompletions_Kind] CHECK ([Kind] IN ('R','E'))
);
