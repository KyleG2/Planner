-- PlannerDb/Stored Procedures/Workouts/SaveWorkout.sql
-- Atomic full strength-log snapshot write. Enforces rowversion and the server creation-based
-- deadline, accepts typed item/set lists and applies finalization cleanup before returning a new
-- version.

CREATE PROCEDURE [Planning].[SaveWorkout]
    @Id INT, @ExpectedVersion BINARY(8), @Title NVARCHAR(150), @LinkedRoutineId INT=NULL,
    @StartedAtUtc DATETIME2(3), @FinishedAtUtc DATETIME2(3)=NULL, @Finalize BIT=0,
    @Items [Planning].[WorkoutItemList] READONLY, @Sets [Planning].[WorkoutSetList] READONLY
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Version BINARY(8), @Created DATETIME2(3), @PreviousLink INT, @LinkName NVARCHAR(150), @Now DATETIME2(3)=SYSUTCDATETIME();
        SELECT @Version=[Version],@Created=[CreatedOnUtc],@PreviousLink=[LinkedRoutineId],@LinkName=[LinkedRoutineName] FROM [Planning].[Workouts] WHERE [Id]=@Id;
        IF @Version IS NULL THROW 51503, 'The workout was not found.', 1;
        IF DATEADD(HOUR,24,@Created)<=@Now THROW 51502, 'This workout is over 24 hours old and cannot be changed.', 1;
        IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version THROW 51501, 'This workout changed in another tab. Reload before editing.', 1;
        IF @Title IS NULL OR LEN(LTRIM(RTRIM(@Title)))=0 OR @Finalize IS NULL THROW 51500, 'Enter a workout title.', 1;
        IF @StartedAtUtc IS NULL OR @StartedAtUtc>DATEADD(MINUTE,5,@Now) OR @StartedAtUtc<DATEADD(HOUR,-48,@Created)
            OR @FinishedAtUtc<@StartedAtUtc OR @FinishedAtUtc>DATEADD(MINUTE,5,@Now) OR DATEDIFF(MINUTE,@StartedAtUtc,@FinishedAtUtc)>1500
            OR (@Finalize=1 AND @FinishedAtUtc IS NULL) THROW 51500, 'Choose valid start and finish times.', 1;
        IF @LinkedRoutineId IS NULL SET @LinkName=NULL;
        ELSE IF @PreviousLink IS NULL OR @LinkedRoutineId<>@PreviousLink
        BEGIN
            SET @LinkName=NULL;
            SELECT @LinkName=[r].[Name] FROM [Planning].[Routines] [r] JOIN [Planning].[RoutineTypes] [t] ON [t].[Id]=[r].[TypeId]
            WHERE [r].[Id]=@LinkedRoutineId AND [t].[Code]=N'Gym';
            IF @LinkName IS NULL THROW 51503, 'Choose an existing gym routine.', 1;
        END;
        IF (SELECT COUNT(*) FROM @Items)>100 OR EXISTS (SELECT 1 FROM @Items WHERE [SetCount] NOT BETWEEN 1 AND 5 OR [Position]<1 OR [RestSeconds]<0)
            OR EXISTS (SELECT 1 FROM @Items [i] WHERE NOT EXISTS(SELECT 1 FROM [Planning].[Exercises] [e] WHERE [e].[Id]=[i].[ExerciseId]))
            OR COALESCE((SELECT MAX([Position]) FROM @Items),0)<>(SELECT COUNT(*) FROM @Items)
            THROW 51500, 'Choose valid exercises, positions and one to five sets.', 1;
        IF EXISTS (SELECT 1 FROM @Sets WHERE [SetNumber] NOT BETWEEN 1 AND 5 OR [Reps]<0 OR [Reps]>100 OR [Weight]<0)
            OR EXISTS (SELECT 1 FROM @Sets [s] LEFT JOIN @Items [i] ON [i].[Id]=[s].[ItemId] WHERE [i].[Id] IS NULL OR [s].[SetNumber]>[i].[SetCount])
            OR EXISTS (SELECT 1 FROM @Items [i] WHERE (SELECT COUNT(*) FROM @Sets [s] WHERE [s].[ItemId]=[i].[Id])<>[i].[SetCount])
            OR EXISTS (SELECT [s].[ItemId] FROM @Sets [s] JOIN @Items [i] ON [i].[Id]=[s].[ItemId] WHERE [i].[AllowDropsets]=0 GROUP BY [s].[ItemId] HAVING MIN([s].[Weight])<>MAX([s].[Weight]))
            THROW 51500, 'Reps must be 0 to 100 and weights must match unless per-set weights are enabled.', 1;
        -- An entire small workout snapshot is atomic. Stable client item IDs
        -- let the browser keep typing while a previous snapshot is in flight.
        DELETE FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@Id;
        INSERT [Planning].[WorkoutItems] ([WorkoutId],[Id],[ExerciseId],[Position],[SetCount],[AllowDropsets],[RestSeconds]) SELECT @Id,[Id],[ExerciseId],[Position],[SetCount],[AllowDropsets],[RestSeconds] FROM @Items;
        INSERT [Planning].[WorkoutSets] ([WorkoutId],[ItemId],[SetNumber],[Reps],[Weight]) SELECT @Id,[ItemId],[SetNumber],COALESCE([Reps],0),[Weight] FROM @Sets;
        UPDATE [Planning].[Workouts] SET [Title]=LTRIM(RTRIM(@Title)),[LinkedRoutineId]=@LinkedRoutineId,[LinkedRoutineName]=@LinkName,
            [StartedAtUtc]=@StartedAtUtc,[FinishedAtUtc]=@FinishedAtUtc,[IsFinalized]=0,
            [CompletedAtUtc]=CASE WHEN @Finalize=1 THEN COALESCE([CompletedAtUtc],@Now) END WHERE [Id]=@Id;
        IF @Finalize=1 EXEC [PlanningInternal].[TrimWorkout] @Id=@Id;
        SELECT [Version] FROM [Planning].[Workouts] WHERE [Id]=@Id;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
