CREATE TABLE [Planning].[WorkoutItems]
(
    CONSTRAINT [UQ_WorkoutItems_Owner_1] UNIQUE ([OwnerId],[WorkoutId], [Id]),
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_WorkoutItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [WorkoutId] INT NOT NULL,
    [Id] UNIQUEIDENTIFIER NOT NULL,
    [ExerciseId] INT NOT NULL,
    [Position] INT NOT NULL,
    [SetCount] TINYINT NOT NULL,
    [AllowDropsets] BIT NOT NULL,
    [RestSeconds] INT NOT NULL CONSTRAINT [DF_WorkoutItems_RestSeconds] DEFAULT 0,
    CONSTRAINT [PK_WorkoutItems] PRIMARY KEY ([WorkoutId], [Id]),
    CONSTRAINT [UQ_WorkoutItems_Position] UNIQUE ([WorkoutId], [Position]),
    CONSTRAINT [FK_WorkoutItems_Workout] FOREIGN KEY ([OwnerId],[WorkoutId]) REFERENCES [Planning].[Workouts] ([OwnerId],[Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_WorkoutItems_Exercise] FOREIGN KEY ([OwnerId],[ExerciseId]) REFERENCES [Planning].[Exercises] ([OwnerId],[Id]),
    CONSTRAINT [CK_WorkoutItems_Position] CHECK ([Position] > 0),
    CONSTRAINT [CK_WorkoutItems_RestSeconds] CHECK ([RestSeconds] >= 0),
    CONSTRAINT [CK_WorkoutItems_SetCount] CHECK ([SetCount] BETWEEN 1 AND 5)
);
