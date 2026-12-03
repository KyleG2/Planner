CREATE TABLE [Planning].[BankHolidaySync]
(
    [Id] TINYINT NOT NULL CONSTRAINT [PK_BankHolidaySync] PRIMARY KEY,
    [LastSuccessUtc] DATETIME2(0) NOT NULL,
    CONSTRAINT [CK_BankHolidaySync_Singleton] CHECK ([Id] = 1)
);
