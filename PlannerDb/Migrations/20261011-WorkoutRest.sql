-- Existing, owner-scoped installations only. The deployment helper wraps this
-- script in a transaction. Back up and test on a restored database first.
IF COL_LENGTH(N'Planning.WorkoutItems', N'OwnerId') IS NULL
    THROW 51500, 'Complete the account/ownership upgrade before adding workout rest times.', 1;
IF COL_LENGTH(N'Planning.WorkoutItems', N'RestSeconds') IS NULL
    ALTER TABLE [Planning].[WorkoutItems] ADD [RestSeconds] INT NOT NULL
        CONSTRAINT [DF_WorkoutItems_RestSeconds] DEFAULT 0 WITH VALUES;
GO
IF OBJECT_ID(N'Planning.CK_WorkoutItems_RestSeconds', N'C') IS NULL
    ALTER TABLE [Planning].[WorkoutItems] ADD CONSTRAINT [CK_WorkoutItems_RestSeconds] CHECK ([RestSeconds] >= 0);
GO
-- Table-valued types cannot be altered. Recreate their sole dependent procedure
-- in this transaction, then restore its schema-level execution/type permissions.
IF OBJECT_ID(N'Planning.SaveWorkout', N'P') IS NOT NULL DROP PROCEDURE [Planning].[SaveWorkout];
IF TYPE_ID(N'Planning.WorkoutItemList') IS NOT NULL DROP TYPE [Planning].[WorkoutItemList];
GO
CREATE TYPE [Planning].[WorkoutItemList] AS TABLE
(
    [Id] UNIQUEIDENTIFIER NOT NULL PRIMARY KEY,
    [ExerciseId] INT NOT NULL,
    [Position] INT NOT NULL UNIQUE,
    [SetCount] TINYINT NOT NULL,
    [AllowDropsets] BIT NOT NULL,
    [RestSeconds] INT NOT NULL DEFAULT 0
);

GO
CREATE OR ALTER PROCEDURE [Planning].[CreateWorkout]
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

GO
CREATE OR ALTER PROCEDURE [Planning].[SaveWorkout]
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
            [StartedAtUtc]=@StartedAtUtc,[FinishedAtUtc]=@FinishedAtUtc,[IsFinalized]=0 WHERE [Id]=@Id;
        IF @Finalize=1 EXEC [PlanningInternal].[TrimWorkout] @Id=@Id;
        SELECT [Version] FROM [Planning].[Workouts] WHERE [Id]=@Id;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[GetWorkout] @Id INT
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

GO
CREATE OR ALTER PROCEDURE [Planning].[GetWorkoutHistory]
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
        SELECT [w].[Id],ROW_NUMBER() OVER(ORDER BY [w].[CreatedOnUtc],[w].[Id]) FROM [Planning].[Workouts] [w]
        WHERE (@RoutineId IS NULL OR [w].[LinkedRoutineId]=@RoutineId) AND EXISTS
            (SELECT 1 FROM [Planning].[WorkoutItems] [i] JOIN @Columns [c] ON [c].[Id]=[i].[ExerciseId]
             JOIN [Planning].[WorkoutSets] [s] ON [s].[WorkoutId]=[i].[WorkoutId] AND [s].[ItemId]=[i].[Id]
             WHERE [i].[WorkoutId]=[w].[Id] AND [s].[Reps]>0);
        DECLARE @Total INT=(SELECT COUNT(*) FROM @Matches), @Pages INT;
        SET @Pages=CASE WHEN @Total=0 THEN 1 ELSE (@Total-1)/@PageSize+1 END;
        SET @Page=CASE WHEN @Page IS NULL OR @Page>@Pages THEN @Pages ELSE @Page END;
        SELECT @Total AS [TotalCount],@Page AS [PageNumber],@PageSize AS [PageSize],@Pages AS [TotalPages];
        SELECT [Id],[Name] FROM @Columns ORDER BY [Name],[Id];
        DECLARE @Visible TABLE ([Id] INT PRIMARY KEY);
        INSERT @Visible SELECT [Id] FROM @Matches WHERE [Ordinal] BETWEEN (CONVERT(BIGINT,@Page)-1)*@PageSize+1 AND CONVERT(BIGINT,@Page)*@PageSize;
        SELECT [w].[Id],[w].[Title],[w].[LocalDate],[w].[CreatedOnUtc],[w].[StartedAtUtc],[w].[FinishedAtUtc],[w].[LinkedRoutineName],
            CONVERT(BIT,CASE WHEN DATEADD(HOUR,24,[w].[CreatedOnUtc])<=SYSUTCDATETIME() THEN 1 ELSE 0 END) AS [IsLocked],[w].[IsFinalized]
        FROM [Planning].[Workouts] [w] JOIN @Visible [v] ON [v].[Id]=[w].[Id] ORDER BY [w].[CreatedOnUtc],[w].[Id];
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

GO
GRANT REFERENCES ON TYPE::[Planning].[WorkoutItemList] TO [PlannerApplication];
GO
