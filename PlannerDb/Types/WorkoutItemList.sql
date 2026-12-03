CREATE TYPE [Planning].[WorkoutItemList] AS TABLE
(
    [Id] UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    [ExerciseId] INT NOT NULL,
    [Position] INT NOT NULL UNIQUE,
    [SetCount] TINYINT NOT NULL,
    [AllowDropsets] BIT NOT NULL,
    [RestSeconds] INT NOT NULL DEFAULT 0
);
