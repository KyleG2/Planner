CREATE TABLE [Planning].[Exercises]
(
    CONSTRAINT [UQ_Exercises_Owner_1] UNIQUE ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Exercises_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Exercises] PRIMARY KEY,
    [Name] NVARCHAR(150) COLLATE Latin1_General_100_CI_AS NOT NULL,
    CONSTRAINT [UQ_Exercises_Name] UNIQUE ([OwnerId],[Name]),
    CONSTRAINT [CK_Exercises_Name] CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
);
