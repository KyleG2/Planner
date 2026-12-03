CREATE TABLE [Planning].[EditorDrafts]
(
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_EditorDrafts_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Kind] CHAR(1) NOT NULL,
    [SourceId] INT NULL,
    [State] VARCHAR(10) NOT NULL CONSTRAINT [DF_EditorDrafts_State] DEFAULT 'Open',
    [Original] NVARCHAR(MAX) NOT NULL,
    [Working] NVARCHAR(MAX) NOT NULL,
    [SourceVersion] BINARY(8) NULL,
    [TimingVersion] BINARY(8) NULL,
    [CalendarVersion] BINARY(8) NULL,
    [ResultId] INT NULL,
    [UpdatedOnUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_EditorDrafts_Updated] DEFAULT SYSUTCDATETIME(),
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_EditorDrafts] PRIMARY KEY ([OwnerId],[Id]),
    CONSTRAINT [CK_EditorDrafts_Kind] CHECK ([Kind] IN ('R','E')),
    CONSTRAINT [CK_EditorDrafts_State] CHECK ([State] IN ('Open','Committed','Discarded')),
    CONSTRAINT [CK_EditorDrafts_Json] CHECK (ISJSON([Original],OBJECT)=1 AND ISJSON([Working],OBJECT)=1)
);
GO
CREATE UNIQUE INDEX [UX_EditorDrafts_OpenSource] ON [Planning].[EditorDrafts]([OwnerId],[Kind],[SourceId]) WHERE [State]='Open' AND [SourceId] IS NOT NULL;
