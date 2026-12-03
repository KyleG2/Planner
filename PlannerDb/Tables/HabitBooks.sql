/* A month contains a snapshot, never a reference to a mutable template. */
CREATE TABLE [Planning].[HabitBooks]
(
    [Id] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [PK_HabitBooks] PRIMARY KEY,
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_HabitBooks_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Month] DATE NULL,
    [Title] NVARCHAR(100) NOT NULL,
    [TimeZoneId] NVARCHAR(100) NOT NULL,
    [Definitions] NVARCHAR(MAX) NOT NULL CONSTRAINT [DF_HabitBooks_Definitions] DEFAULT N'[]',
    [ModifiedOnUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_HabitBooks_Modified] DEFAULT SYSUTCDATETIME(),
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [UQ_HabitBooks_Owner] UNIQUE ([OwnerId],[Id]),
    CONSTRAINT [CK_HabitBooks_Month] CHECK ([Month] IS NULL OR DAY([Month])=1),
    CONSTRAINT [CK_HabitBooks_Definitions] CHECK (ISJSON([Definitions],ARRAY)=1),
    CONSTRAINT [CK_HabitBooks_Title] CHECK (LEN(LTRIM(RTRIM([Title])))>0)
);
