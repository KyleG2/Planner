/*
Purpose:
    Ordered top-level placements owned by a routine.
Target rule:
    Exactly one of ContainerId, ReferencedRoutineId, or StepId is populated.
    Containers and steps are owned content; a referenced routine remains an
    independent reusable routine and this row is only a link to it.
Ordering:
    Position is unique among all item kinds belonging to one parent routine.
*/
CREATE TABLE [Planning].[RoutineItems]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_RoutineItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [ParentRoutineId] INT NOT NULL,
    [ContainerId] INT NULL,
    [ReferencedRoutineId] INT NULL,
    [StepId] INT NULL,
    [Position] INT NOT NULL,

    CONSTRAINT [PK_RoutineItems]
        PRIMARY KEY ([Id]),

    CONSTRAINT [FK_RoutineItems_ParentRoutine] FOREIGN KEY ([OwnerId],[ParentRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]),

    CONSTRAINT [FK_RoutineItems_Container] FOREIGN KEY ([OwnerId],[ContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]),

    CONSTRAINT [FK_RoutineItems_ReferencedRoutine] FOREIGN KEY ([OwnerId],[ReferencedRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]),

    CONSTRAINT [FK_RoutineItems_Step] FOREIGN KEY ([OwnerId],[StepId]) REFERENCES [Planning].[Steps] ([OwnerId],[Id]),

    CONSTRAINT [CK_RoutineItems_ExactlyOneTarget]
        CHECK
        (
            (CASE WHEN [ContainerId] IS NULL THEN 0 ELSE 1 END) +
            (CASE WHEN [ReferencedRoutineId] IS NULL THEN 0 ELSE 1 END) +
            (CASE WHEN [StepId] IS NULL THEN 0 ELSE 1 END) = 1
        ),

    CONSTRAINT [CK_RoutineItems_Position]
        CHECK ([Position] > 0),

    CONSTRAINT [CK_RoutineItems_NoDirectSelfReference]
        CHECK ([ReferencedRoutineId] IS NULL OR [ReferencedRoutineId] <> [ParentRoutineId])
);
