/*
Purpose:
    Ordered placements inside a container. These rows allow containers, steps,
    and routine references to be interleaved in one sequence.
Target rule:
    Exactly one target column is populated. Containers and steps are owned;
    referenced routines remain independent. Indirect cycles are prevented by
    placement/move procedures rather than by the direct self-reference check.
*/
CREATE TABLE [Planning].[ContainerItems]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_ContainerItems_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Id] INT IDENTITY(1, 1) NOT NULL,
    [ParentContainerId] INT NOT NULL,
    [ContainerId] INT NULL,
    [ReferencedRoutineId] INT NULL,
    [StepId] INT NULL,
    [Position] INT NOT NULL,

    CONSTRAINT [PK_ContainerItems]
        PRIMARY KEY ([Id]),

    CONSTRAINT [FK_ContainerItems_ParentContainer] FOREIGN KEY ([OwnerId],[ParentContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]),

    CONSTRAINT [FK_ContainerItems_Container] FOREIGN KEY ([OwnerId],[ContainerId]) REFERENCES [Planning].[Containers] ([OwnerId],[Id]),

    CONSTRAINT [FK_ContainerItems_ReferencedRoutine] FOREIGN KEY ([OwnerId],[ReferencedRoutineId]) REFERENCES [Planning].[Routines] ([OwnerId],[Id]),

    CONSTRAINT [FK_ContainerItems_Step] FOREIGN KEY ([OwnerId],[StepId]) REFERENCES [Planning].[Steps] ([OwnerId],[Id]),

    CONSTRAINT [CK_ContainerItems_ExactlyOneTarget]
        CHECK
        (
            (CASE WHEN [ContainerId] IS NULL THEN 0 ELSE 1 END) +
            (CASE WHEN [ReferencedRoutineId] IS NULL THEN 0 ELSE 1 END) +
            (CASE WHEN [StepId] IS NULL THEN 0 ELSE 1 END) = 1
        ),

    CONSTRAINT [CK_ContainerItems_Position]
        CHECK ([Position] > 0),

    CONSTRAINT [CK_ContainerItems_NoDirectSelfReference]
        CHECK ([ContainerId] IS NULL OR [ContainerId] <> [ParentContainerId])
);
