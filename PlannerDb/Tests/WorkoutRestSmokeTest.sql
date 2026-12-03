SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE N'%Tests' THROW 51599, 'Use a disposable database ending in Tests.', 1;
BEGIN TRY
    BEGIN TRANSACTION;
    DECLARE @Owner UNIQUEIDENTIFIER=NEWID(), @Exercise INT, @Routine INT, @Workout INT, @Copy INT,
        @Capped BIT, @Token UNIQUEIDENTIFIER=NEWID(), @Today DATE=CONVERT(DATE,SYSUTCDATETIME());
    EXEC [PlanningInternal].[ProvisionOwner] @Owner,0;
    EXEC sys.sp_set_session_context @key=N'PlannerOwnerId', @value=@Owner;
    EXEC [Planning].[CreateExercise] @Name=N'Rest migration exercise', @Id=@Exercise OUTPUT;
    INSERT [Planning].[Routines] ([Name],[TypeId]) SELECT N'Rest migration routine',[Id] FROM [Planning].[RoutineTypes] WHERE [Code]=N'Gym';
    SET @Routine=CONVERT(INT,SCOPE_IDENTITY());
    INSERT [Planning].[GymRoutineItems] ([RoutineId],[ExerciseId],[Position],[Weight],[Sets],[RestAfterSets]) VALUES (@Routine,@Exercise,1,20,3,90);
    EXEC [Planning].[CreateWorkout] @CreationToken=@Token,@TimeZoneId=N'Etc/UTC',@LocalDate=@Today,@SourceRoutineId=@Routine,@Id=@Workout OUTPUT,@TemplateCapped=@Capped OUTPUT;
    IF NOT EXISTS(SELECT 1 FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@Workout AND [RestSeconds]=90)
        THROW 51599, 'Routine rest was not copied into the workout.', 1;
    DECLARE @Items [Planning].[WorkoutItemList], @Sets [Planning].[WorkoutSetList], @Item UNIQUEIDENTIFIER, @Version BINARY(8), @Started DATETIME2(3);
    SELECT @Item=[Id] FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@Workout;
    SELECT @Version=[Version],@Started=[StartedAtUtc] FROM [Planning].[Workouts] WHERE [Id]=@Workout;
    INSERT @Items VALUES (@Item,@Exercise,1,1,0,125);
    INSERT @Sets VALUES (@Item,1,8,20);
    EXEC [Planning].[SaveWorkout] @Workout,@Version,N'Rest save test',@Routine,@Started,NULL,0,@Items,@Sets;
    IF NOT EXISTS(SELECT 1 FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@Workout AND [RestSeconds]=125)
        THROW 51599, 'Changed rest was not saved.', 1;
    SET @Token=NEWID();
    EXEC [Planning].[CreateWorkout] @CreationToken=@Token,@TimeZoneId=N'Etc/UTC',@LocalDate=@Today,@SourceWorkoutId=@Workout,@Id=@Copy OUTPUT,@TemplateCapped=@Capped OUTPUT;
    IF NOT EXISTS(SELECT 1 FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@Copy AND [RestSeconds]=125)
        THROW 51599, 'Previous workout rest was not copied.', 1;
    IF NOT EXISTS(SELECT 1 FROM [Planning].[WorkoutSets] WHERE [WorkoutId]=@Workout AND [Reps]=8 AND [Weight]=20)
        THROW 51599, 'Rest changes damaged workout sets.', 1;
    EXEC [Planning].[GetWorkout] @Workout;
    ROLLBACK TRANSACTION;
    PRINT 'PASS: routine copying, save, previous-workout copying, and set preservation. Test data rolled back.';
END TRY
BEGIN CATCH
    IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;
