/*
Purpose:
    Specialised ordered content for a Gym routine.
Compatibility:
    The foreign key proves that RoutineId exists; public procedures additionally
    verify that its type code is Gym. General item procedures reject Gym parents.
Units:
    Weight is an exact decimal value; RestAfterSets is currently an integer whose
    unit must be treated consistently by the application (intended as seconds).
*/
CREATE TABLE [Planning].[GymRoutineItems]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_GymRoutineItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [RoutineId] INT NOT NULL,
    [ExerciseId] INT NOT NULL,
    [Weight] DECIMAL(8, 2) NOT NULL,
    [Sets] INT NOT NULL,
    [RestAfterSets] INT NOT NULL,
    [Position] INT NOT NULL,

    CONSTRAINT [PK_GymRoutineItems]
        PRIMARY KEY ([Id]),

    CONSTRAINT [FK_GymRoutineItems_Routine] FOREIGN KEY ([OwnerId],[RoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]),

    CONSTRAINT [FK_GymRoutineItems_Exercise] FOREIGN KEY ([OwnerId],[ExerciseId]) REFERENCES [Planning].[Exercises] ([OwnerId],[Id]),

    CONSTRAINT [CK_GymRoutineItems_Weight]
        CHECK ([Weight] >= 0),

    CONSTRAINT [CK_GymRoutineItems_Sets]
        CHECK ([Sets] > 0),

    CONSTRAINT [CK_GymRoutineItems_RestAfterSets]
        CHECK ([RestAfterSets] >= 0),

    CONSTRAINT [CK_GymRoutineItems_Position]
        CHECK ([Position] > 0)
);
