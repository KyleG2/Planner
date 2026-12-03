-- PlannerDb/Stored Procedures/Workouts/GetWorkoutHistory.sql
-- Strength comparison query for selected exercises or a linked gym routine. Returns paging
-- metadata, exercise columns, workout headers, items and sets for WorkoutRepository to join without
-- merging repeated entries.

CREATE PROCEDURE [Planning].[GetWorkoutHistory]
    @ExerciseIds [Planning].[IdList] READONLY, @RoutineId INT=NULL, @Page INT=NULL, @PageSize INT=10
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Page<1 OR @PageSize NOT BETWEEN 1 AND 50 OR (@RoutineId IS NULL AND NOT EXISTS(SELECT 1 FROM @ExerciseIds))
        OR (@RoutineId IS NOT NULL AND EXISTS(SELECT 1 FROM @ExerciseIds)) THROW 51500, 'Choose exercises or a routine to view.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Columns TABLE ([Id] INT PRIMARY KEY,[Name] NVARCHAR(150));
        IF @RoutineId IS NULL
            INSERT @Columns SELECT [e].[Id],[e].[Name] FROM [Planning].[Exercises] [e] JOIN @ExerciseIds [ids] ON [ids].[Id]=[e].[Id];
        ELSE
            INSERT @Columns SELECT DISTINCT [e].[Id],[e].[Name] FROM [Planning].[Workouts] [w]
            JOIN [Planning].[WorkoutItems] [i] ON [i].[WorkoutId]=[w].[Id] JOIN [Planning].[Exercises] [e] ON [e].[Id]=[i].[ExerciseId]
            WHERE [w].[LinkedRoutineId]=@RoutineId AND EXISTS(SELECT 1 FROM [Planning].[WorkoutSets] [s] WHERE [s].[WorkoutId]=[w].[Id] AND [s].[ItemId]=[i].[Id] AND [s].[Reps]>0);
        DECLARE @Matches TABLE ([Id] INT PRIMARY KEY,[Ordinal] BIGINT);
        INSERT @Matches
        SELECT [w].[Id],ROW_NUMBER() OVER(ORDER BY [w].[CreatedOnUtc] DESC,[w].[Id] DESC) FROM [Planning].[Workouts] [w]
        WHERE (@RoutineId IS NULL OR [w].[LinkedRoutineId]=@RoutineId) AND EXISTS
            (SELECT 1 FROM [Planning].[WorkoutItems] [i] JOIN @Columns [c] ON [c].[Id]=[i].[ExerciseId]
             JOIN [Planning].[WorkoutSets] [s] ON [s].[WorkoutId]=[i].[WorkoutId] AND [s].[ItemId]=[i].[Id]
             WHERE [i].[WorkoutId]=[w].[Id] AND [s].[Reps]>0);
        DECLARE @Total INT=(SELECT COUNT(*) FROM @Matches), @Pages INT;
        SET @Pages=CASE WHEN @Total=0 THEN 1 ELSE (@Total-1)/@PageSize+1 END;
        SET @Page=CASE WHEN @Page IS NULL THEN 1 WHEN @Page>@Pages THEN @Pages ELSE @Page END;
        SELECT @Total AS [TotalCount],@Page AS [PageNumber],@PageSize AS [PageSize],@Pages AS [TotalPages];
        SELECT [Id],[Name] FROM @Columns ORDER BY [Name],[Id];
        DECLARE @Visible TABLE ([Id] INT PRIMARY KEY);
        INSERT @Visible SELECT [Id] FROM @Matches WHERE [Ordinal] BETWEEN (CONVERT(BIGINT,@Page)-1)*@PageSize+1 AND CONVERT(BIGINT,@Page)*@PageSize;
        SELECT [w].[Id],[w].[Title],[w].[LocalDate],[w].[CreatedOnUtc],[w].[StartedAtUtc],[w].[FinishedAtUtc],[w].[LinkedRoutineName],
            CONVERT(BIT,CASE WHEN DATEADD(HOUR,24,[w].[CreatedOnUtc])<=SYSUTCDATETIME() THEN 1 ELSE 0 END) AS [IsLocked],[w].[IsFinalized]
        FROM [Planning].[Workouts] [w] JOIN @Visible [v] ON [v].[Id]=[w].[Id] ORDER BY [w].[CreatedOnUtc] DESC,[w].[Id] DESC;
        SELECT [i].[WorkoutId],[i].[Id],[i].[ExerciseId],[e].[Name] AS [ExerciseName],[i].[Position],[last].[N] AS [SetCount],[i].[AllowDropsets],[i].[RestSeconds]
        FROM [Planning].[WorkoutItems] [i] JOIN @Visible [v] ON [v].[Id]=[i].[WorkoutId] JOIN @Columns [e] ON [e].[Id]=[i].[ExerciseId]
        CROSS APPLY (SELECT MAX([SetNumber]) [N] FROM [Planning].[WorkoutSets] [s] WHERE [s].[WorkoutId]=[i].[WorkoutId] AND [s].[ItemId]=[i].[Id] AND [s].[Reps]>0) [last]
        WHERE [last].[N] IS NOT NULL ORDER BY [i].[WorkoutId],[i].[Position];
        SELECT [s].[WorkoutId],[s].[ItemId],[s].[SetNumber],[s].[Reps],[s].[Weight]
        FROM [Planning].[WorkoutSets] [s] JOIN @Visible [v] ON [v].[Id]=[s].[WorkoutId]
        JOIN [Planning].[WorkoutItems] [i] ON [i].[WorkoutId]=[s].[WorkoutId] AND [i].[Id]=[s].[ItemId] JOIN @Columns [e] ON [e].[Id]=[i].[ExerciseId]
        WHERE [s].[SetNumber]<=(SELECT MAX([last].[SetNumber]) FROM [Planning].[WorkoutSets] [last] WHERE [last].[WorkoutId]=[s].[WorkoutId] AND [last].[ItemId]=[s].[ItemId] AND [last].[Reps]>0)
        ORDER BY [s].[WorkoutId],[s].[ItemId],[s].[SetNumber];
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
