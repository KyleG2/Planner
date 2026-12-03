CREATE TYPE [Planning].[BankHolidayList] AS TABLE
(
    [Region] NVARCHAR(30) NOT NULL,
    [Date] DATE NOT NULL,
    [Name] NVARCHAR(150) NOT NULL,
    PRIMARY KEY ([Region], [Date])
);
