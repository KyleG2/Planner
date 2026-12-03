/*
Purpose:
    Stores container content only. Parentage and ordering deliberately live in
    RoutineItems or ContainerItems rather than in this table.
Ownership:
    A container is single-owner content. Controlled procedures ensure it has
    exactly one placement across the two item tables; copying creates a new Id.
*/
CREATE TABLE [Planning].[Containers]
(
    CONSTRAINT [UQ_Containers_Owner_1] UNIQUE ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Containers_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [Name] NVARCHAR(75) NOT NULL,

    CONSTRAINT [PK_Containers]
        PRIMARY KEY ([Id]),

    CONSTRAINT [CK_Containers_Name_NotBlank]
        CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
);
