/*
Purpose:
    Stores the shared properties of every routine, irrespective of renderer.
Key rules:
    TypeId selects the routine's specialised behaviour. Type changes are not
    exposed by the current procedures, avoiding incompatible existing items.
    ModifiedOn represents changes to the routine or its owned item structure.
*/
CREATE TABLE [Planning].[Routines]
(
    CONSTRAINT [UQ_Routines_Owner_1] UNIQUE ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Routines_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [Name] NVARCHAR(150) NOT NULL,
    [CreatedOn] DATETIME2(0) NOT NULL
        CONSTRAINT [DF_Routines_CreatedOn] DEFAULT (SYSUTCDATETIME()),
    [ModifiedOn] DATETIME2(0) NULL,
    [TypeId] INT NOT NULL,
    [ScheduleOptions] NVARCHAR(MAX) NULL,
    [RuleFrom] DATE NULL,
    [Version] ROWVERSION NOT NULL,

    CONSTRAINT [PK_Routines]
        PRIMARY KEY ([Id]),

    CONSTRAINT [FK_Routines_RoutineTypes]
        FOREIGN KEY ([TypeId])
        REFERENCES [Planning].[RoutineTypes] ([Id]),

    CONSTRAINT [CK_Routines_Name_NotBlank]
        CHECK (LEN(LTRIM(RTRIM([Name]))) > 0)
);
