CREATE PROCEDURE [PlanningInternal].[TrimWorkout] @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    -- Draft rows retain planned sets. Finishing/locking removes unused entries
    -- and trailing zero sets, while preserving zero-rep gaps before later work.
    DELETE [i] FROM [Planning].[WorkoutItems] [i]
    WHERE [i].[WorkoutId]=@Id AND NOT EXISTS
        (SELECT 1 FROM [Planning].[WorkoutSets] [s] WHERE [s].[WorkoutId]=@Id AND [s].[ItemId]=[i].[Id] AND [s].[Reps]>0);
    UPDATE [i] SET [SetCount] = [last].[N]
    FROM [Planning].[WorkoutItems] [i]
    CROSS APPLY (SELECT MAX([SetNumber]) [N] FROM [Planning].[WorkoutSets] [s] WHERE [s].[WorkoutId]=@Id AND [s].[ItemId]=[i].[Id] AND [s].[Reps]>0) [last]
    WHERE [i].[WorkoutId]=@Id;
    DELETE [s] FROM [Planning].[WorkoutSets] [s] JOIN [Planning].[WorkoutItems] [i] ON [i].[WorkoutId]=[s].[WorkoutId] AND [i].[Id]=[s].[ItemId]
    WHERE [s].[WorkoutId]=@Id AND [s].[SetNumber]>[i].[SetCount];
    UPDATE [Planning].[Workouts] SET [IsFinalized]=1 WHERE [Id]=@Id AND [IsFinalized]=0;
END;
