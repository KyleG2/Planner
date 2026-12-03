/* One profile until logins are introduced. Weekday bits: Mon=1 ... Sun=64. */
CREATE TABLE [Planning].[PlannerSettings]
(
    CONSTRAINT [PK_PlannerSettings] PRIMARY KEY ([OwnerId],[Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlannerSettings_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] TINYINT NOT NULL ,
    [BankHolidaysAreDaysOff] BIT NOT NULL CONSTRAINT [DF_PlannerSettings_BankHolidays] DEFAULT (1),
    [BankHolidayRegion] NVARCHAR(30) NOT NULL CONSTRAINT [DF_PlannerSettings_Region] DEFAULT (N'england-and-wales'),
    [WorkWeekMask] TINYINT NOT NULL CONSTRAINT [DF_PlannerSettings_WorkWeek] DEFAULT (0),
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [CK_PlannerSettings_Singleton] CHECK ([Id] = 1),
    CONSTRAINT [CK_PlannerSettings_Region] CHECK ([BankHolidayRegion] IN (N'england-and-wales', N'scotland', N'northern-ireland')),
    CONSTRAINT [CK_PlannerSettings_WorkWeek] CHECK ([WorkWeekMask] BETWEEN 0 AND 127)
);
