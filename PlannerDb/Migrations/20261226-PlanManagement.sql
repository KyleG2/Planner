-- Run before loading the updated entry and plan procedures.
IF COL_LENGTH(N'Planning.PlannerEntryDates', N'EndTime') IS NULL
    ALTER TABLE Planning.PlannerEntryDates ADD EndTime TIME(0) NULL;
GO
