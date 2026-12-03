CREATE TYPE [Planning].[WorkoutSetList] AS TABLE
(
    [ItemId] UNIQUEIDENTIFIER NOT NULL,
    [SetNumber] TINYINT NOT NULL,
    [Reps] INT NULL,
    [Weight] DECIMAL(8,2) NOT NULL,
    PRIMARY KEY ([ItemId], [SetNumber])
);
