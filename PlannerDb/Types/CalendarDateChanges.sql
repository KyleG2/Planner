CREATE TYPE [Planning].[CalendarDateChanges] AS TABLE
(
    [Date] DATE NOT NULL PRIMARY KEY,
    [Selected] BIT NULL
);
