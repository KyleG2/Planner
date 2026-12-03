CREATE TABLE [Planning].[WorkoutSets]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_WorkoutSets_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [WorkoutId] INT NOT NULL,
    [ItemId] UNIQUEIDENTIFIER NOT NULL,
    [SetNumber] TINYINT NOT NULL,
    [Reps] INT NOT NULL,
    [Weight] DECIMAL(8,2) NOT NULL,
    CONSTRAINT [PK_WorkoutSets] PRIMARY KEY ([WorkoutId], [ItemId], [SetNumber]),
    CONSTRAINT [FK_WorkoutSets_Item] FOREIGN KEY ([OwnerId],[WorkoutId], [ItemId]) REFERENCES [Planning].[WorkoutItems] ([OwnerId],[WorkoutId], [Id]) ON DELETE CASCADE,
    CONSTRAINT [CK_WorkoutSets_Number] CHECK ([SetNumber] BETWEEN 1 AND 5),
    CONSTRAINT [CK_WorkoutSets_Reps] CHECK ([Reps] BETWEEN 0 AND 100),
    CONSTRAINT [CK_WorkoutSets_Weight] CHECK ([Weight] >= 0)
);
