-- PlannerDb/Stored Procedures/Workouts/GetWorkout.sql
-- Strength snapshot read for header, items and sets. Also trims an expired unfinished draft before
-- returning it; WorkoutRepository reassembles the result sets by stable item identity.

CREATE PROCEDURE [Planning].[GetWorkout] @Id INT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Now DATETIME2(3)=SYSUTCDATETIME();
        IF NOT EXISTS (SELECT 1 FROM [Planning].[Workouts] WHERE [Id]=@Id) THROW 51503, 'The workout was not found.', 1;
        -- On first access after expiry, discard unused draft placeholders. No
        -- user edit is accepted once the original creation timestamp is 24h old.
        IF EXISTS (SELECT 1 FROM [Planning].[Workouts] WHERE [Id]=@Id AND [IsFinalized]=0 AND DATEADD(HOUR,24,[CreatedOnUtc])<=@Now)
            EXEC [PlanningInternal].[TrimWorkout] @Id=@Id;
        SELECT [w].[Id],[w].[Title],[w].[CreatedOnUtc],[w].[TimeZoneId],[w].[LocalDate],[w].[StartedAtUtc],[w].[FinishedAtUtc],
            [w].[LinkedRoutineId],[w].[LinkedRoutineName],[w].[IsFinalized],[w].[Version],DATEADD(HOUR,24,[w].[CreatedOnUtc]) AS [LocksAtUtc],
            CONVERT(BIT,CASE WHEN DATEADD(HOUR,24,[w].[CreatedOnUtc])<=@Now THEN 1 ELSE 0 END) AS [IsLocked],@Now AS [ServerNowUtc],
            CONVERT(BIT,CASE WHEN [r].[Id] IS NOT NULL THEN 1 ELSE 0 END) AS [LinkedRoutineExists]
        FROM [Planning].[Workouts] [w] LEFT JOIN [Planning].[Routines] [r] ON [r].[Id]=[w].[LinkedRoutineId] WHERE [w].[Id]=@Id;
        SELECT [i].[Id],[i].[ExerciseId],[e].[Name] AS [ExerciseName],[i].[Position],[i].[SetCount],[i].[AllowDropsets],[i].[RestSeconds]
        FROM [Planning].[WorkoutItems] [i] JOIN [Planning].[Exercises] [e] ON [e].[Id]=[i].[ExerciseId] WHERE [i].[WorkoutId]=@Id ORDER BY [i].[Position];
        SELECT [ItemId],[SetNumber],[Reps],[Weight] FROM [Planning].[WorkoutSets] WHERE [WorkoutId]=@Id ORDER BY [ItemId],[SetNumber];
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
