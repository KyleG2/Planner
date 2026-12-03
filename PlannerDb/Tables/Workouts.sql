CREATE TABLE [Planning].[Workouts]
(
    CONSTRAINT [UQ_Workouts_CreationToken] UNIQUE ([OwnerId],[CreationToken]),
    CONSTRAINT [UQ_Workouts_Owner_1] UNIQUE ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_Workouts_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_Workouts] PRIMARY KEY,
    [CreationToken] UNIQUEIDENTIFIER NOT NULL,
    [Title] NVARCHAR(150) NOT NULL,
    [CreatedOnUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_Workouts_Created] DEFAULT SYSUTCDATETIME(),
    [TimeZoneId] NVARCHAR(100) NOT NULL,
    [LocalDate] DATE NOT NULL,
    [StartedAtUtc] DATETIME2(3) NOT NULL,
    [FinishedAtUtc] DATETIME2(3) NULL,
    [CompletedAtUtc] DATETIME2(3) NULL,
    -- Stored association, deliberately not a live FK. Renaming a routine does
    -- not rewrite the saved name. DeleteRoutine explicitly clears both link
    -- fields, including on locked logs, while preserving recorded workout data.
    [LinkedRoutineId] INT NULL,
    [LinkedRoutineName] NVARCHAR(150) NULL,
    [IsFinalized] BIT NOT NULL CONSTRAINT [DF_Workouts_Finalized] DEFAULT 0,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [CK_Workouts_Title] CHECK (LEN(LTRIM(RTRIM([Title]))) > 0),
    CONSTRAINT [CK_Workouts_Times] CHECK ([FinishedAtUtc] IS NULL OR [FinishedAtUtc] >= [StartedAtUtc]),
    CONSTRAINT [CK_Workouts_Link] CHECK (([LinkedRoutineId] IS NULL AND [LinkedRoutineName] IS NULL) OR ([LinkedRoutineId] > 0 AND [LinkedRoutineName] IS NOT NULL))
);
