CREATE TABLE [Planning].[PlanTimings]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlanTimings_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Kind] CHAR(1) NOT NULL,
    [Id] INT NOT NULL,
    [Times] NVARCHAR(MAX) NOT NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_PlanTimings] PRIMARY KEY ([OwnerId],[Kind],[Id]),
    CONSTRAINT [CK_PlanTimings_Kind] CHECK ([Kind] IN ('R','E')),
    CONSTRAINT [CK_PlanTimings_Times] CHECK (ISJSON([Times],OBJECT)=1)
);
