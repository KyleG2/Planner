/*
Purpose:
    Stores step content only. Parentage and ordering live in an item table.
Ownership:
    A step is single-owner content. Controlled procedures ensure exactly one
    placement across the two item tables; copying creates a new Id.
*/
CREATE TABLE [Planning].[Steps]
(
    CONSTRAINT [UQ_Steps_Owner_1] UNIQUE ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Steps_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [Text] NVARCHAR(75) NOT NULL,

    CONSTRAINT [PK_Steps]
        PRIMARY KEY ([Id]),

    CONSTRAINT [CK_Steps_Text_NotBlank]
        CHECK (LEN(LTRIM(RTRIM([Text]))) > 0)
);
