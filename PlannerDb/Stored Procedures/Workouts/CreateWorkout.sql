-- PlannerDb/Stored Procedures/Workouts/CreateWorkout.sql
-- Retry-safe workout creation from a gym routine, previous workout or empty source. Copies
-- prescriptions into independent log items, caps sets and returns the retained creation-token
-- result.

CREATE PROCEDURE [Planning].[CreateWorkout]
    @CreationToken UNIQUEIDENTIFIER, @TimeZoneId NVARCHAR(100), @LocalDate DATE,
    @SourceRoutineId INT = NULL, @SourceWorkoutId INT = NULL,
    @Id INT OUTPUT, @TemplateCapped BIT OUTPUT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        SET @Id=NULL; SET @TemplateCapped=0;
        SELECT @Id=[Id] FROM [Planning].[Workouts] WHERE [CreationToken]=@CreationToken;
        IF @Id IS NOT NULL BEGIN COMMIT TRANSACTION; RETURN; END;
        IF @CreationToken IS NULL OR @TimeZoneId IS NULL OR LEN(@TimeZoneId)=0 OR @LocalDate IS NULL
            OR @LocalDate NOT BETWEEN DATEADD(DAY,-1,CONVERT(DATE,SYSUTCDATETIME())) AND DATEADD(DAY,1,CONVERT(DATE,SYSUTCDATETIME()))
            THROW 51500, 'The workout must use the current local date.', 1;
        IF @SourceRoutineId IS NOT NULL AND @SourceWorkoutId IS NOT NULL THROW 51500, 'Choose one workout source.', 1;
        DECLARE @Title NVARCHAR(150)=N'New workout', @LinkedId INT, @LinkedName NVARCHAR(150), @Now DATETIME2(3)=SYSUTCDATETIME();
        IF @SourceRoutineId IS NOT NULL
        BEGIN
            SELECT @LinkedId=[r].[Id], @Title=[r].[Name], @LinkedName=[r].[Name]
            FROM [Planning].[Routines] [r] JOIN [Planning].[RoutineTypes] [t] ON [t].[Id]=[r].[TypeId]
            WHERE [r].[Id]=@SourceRoutineId AND [t].[Code]=N'Gym';
            IF @LinkedId IS NULL THROW 51503, 'Choose an existing gym routine.', 1;
            IF (SELECT COUNT(*) FROM [Planning].[GymRoutineItems] WHERE [RoutineId]=@SourceRoutineId)>100 THROW 51500, 'A workout may contain at most 100 exercise entries.', 1;
            IF EXISTS (SELECT 1 FROM [Planning].[GymRoutineItems] WHERE [RoutineId]=@SourceRoutineId AND [Sets]>5) SET @TemplateCapped=1;
        END;
        IF @SourceWorkoutId IS NOT NULL
        BEGIN
            IF NOT EXISTS (SELECT 1 FROM [Planning].[Workouts] WHERE [Id]=@SourceWorkoutId) THROW 51503, 'The source workout was not found.', 1;
            IF EXISTS (SELECT 1 FROM [Planning].[Workouts] WHERE [Id]=@SourceWorkoutId AND [IsFinalized]=0 AND DATEADD(HOUR,24,[CreatedOnUtc])<=@Now)
                EXEC [PlanningInternal].[TrimWorkout] @Id=@SourceWorkoutId;
            SELECT @Title=[Title], @LinkedId=[LinkedRoutineId], @LinkedName=[LinkedRoutineName] FROM [Planning].[Workouts] WHERE [Id]=@SourceWorkoutId;
        END;
        INSERT [Planning].[Workouts] ([CreationToken],[Title],[CreatedOnUtc],[TimeZoneId],[LocalDate],[StartedAtUtc],[LinkedRoutineId],[LinkedRoutineName])
        VALUES (@CreationToken,@Title,@Now,@TimeZoneId,@LocalDate,@Now,@LinkedId,@LinkedName);
        SET @Id=CONVERT(INT,SCOPE_IDENTITY());
        DECLARE @Copied TABLE ([NewId] UNIQUEIDENTIFIER, [OldId] UNIQUEIDENTIFIER, [ExerciseId] INT, [Position] INT, [SetCount] TINYINT, [Dropsets] BIT, [Weight] DECIMAL(8,2), [RestSeconds] INT);
        IF @SourceRoutineId IS NOT NULL
            INSERT @Copied SELECT NEWID(),NULL,[ExerciseId],ROW_NUMBER() OVER(ORDER BY [Position],[Id]),CASE WHEN [Sets]>5 THEN 5 ELSE [Sets] END,0,[Weight],[RestAfterSets]
            FROM [Planning].[GymRoutineItems] WHERE [RoutineId]=@SourceRoutineId;
        IF @SourceWorkoutId IS NOT NULL
            INSERT @Copied SELECT NEWID(),[Id],[ExerciseId],ROW_NUMBER() OVER(ORDER BY [Position],[Id]),[SetCount],[AllowDropsets],0,[RestSeconds]
            FROM [Planning].[WorkoutItems] WHERE [WorkoutId]=@SourceWorkoutId;
        INSERT [Planning].[WorkoutItems] ([WorkoutId],[Id],[ExerciseId],[Position],[SetCount],[AllowDropsets],[RestSeconds]) SELECT @Id,[NewId],[ExerciseId],[Position],[SetCount],[Dropsets],[RestSeconds] FROM @Copied;
        INSERT [Planning].[WorkoutSets] ([WorkoutId],[ItemId],[SetNumber],[Reps],[Weight])
        SELECT @Id,[c].[NewId],[n].[N],0,COALESCE([old].[Weight],[c].[Weight])
        FROM @Copied [c] CROSS JOIN (VALUES (1),(2),(3),(4),(5)) [n]([N])
        LEFT JOIN [Planning].[WorkoutSets] [old] ON [old].[WorkoutId]=@SourceWorkoutId AND [old].[ItemId]=[c].[OldId] AND [old].[SetNumber]=[n].[N]
        WHERE [n].[N]<=[c].[SetCount];
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
