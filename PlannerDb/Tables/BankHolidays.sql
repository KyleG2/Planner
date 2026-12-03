CREATE TABLE [Planning].[BankHolidays]
(
    [Region] NVARCHAR(30) NOT NULL,
    [Date] DATE NOT NULL,
    [Name] NVARCHAR(150) NOT NULL,
    CONSTRAINT [PK_BankHolidays] PRIMARY KEY ([Region], [Date]),
    CONSTRAINT [CK_BankHolidays_Region] CHECK ([Region] IN (N'england-and-wales', N'scotland', N'northern-ireland'))
);
