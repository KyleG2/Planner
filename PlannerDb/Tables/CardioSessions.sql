CREATE TABLE [Planning].[CardioSessions]
(
    [Id] INT IDENTITY(1,1) NOT NULL CONSTRAINT [PK_CardioSessions] PRIMARY KEY,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_CardioSessions_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [CreationToken] UNIQUEIDENTIFIER NOT NULL,
    [Activity] NVARCHAR(75) NOT NULL,
    [Title] NVARCHAR(150) NOT NULL,
    [CreatedOnUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_CardioSessions_Created] DEFAULT SYSUTCDATETIME(),
    [TimeZoneId] NVARCHAR(100) NOT NULL,
    [LocalDate] DATE NOT NULL,
    [StartedAtUtc] DATETIME2(3) NOT NULL,
    [DurationSeconds] INT NULL,
    [DistanceKm] DECIMAL(9,3) NULL,
    [Notes] NVARCHAR(500) NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [UQ_CardioSessions_Token] UNIQUE ([OwnerId],[CreationToken]),
    CONSTRAINT [CK_CardioSessions_Text] CHECK (LEN(LTRIM(RTRIM([Activity])))>0 AND LEN(LTRIM(RTRIM([Title])))>0),
    CONSTRAINT [CK_CardioSessions_Duration] CHECK ([DurationSeconds] BETWEEN 1 AND 86400),
    CONSTRAINT [CK_CardioSessions_Distance] CHECK ([DistanceKm] BETWEEN 0 AND 99999.999)
);
