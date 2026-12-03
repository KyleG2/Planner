-- Cumulative upgrade for owner-scoped Planner installations. Back up first.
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

GO
IF OBJECT_ID(N'Planning.PlanTimings',N'U') IS NULL
CREATE TABLE [Planning].[PlanTimings]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlanTimings_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Kind] CHAR(1) NOT NULL,
    [Id] INT NOT NULL,
    [Times] NVARCHAR(MAX) NOT NULL,
    [Version] ROWVERSION NOT NULL,
    CONSTRAINT [PK_PlanTimings] PRIMARY KEY ([OwnerId],[Kind],[Id]),
    CONSTRAINT [CK_PlanTimings_Kind] CHECK ([Kind] IN ('R','E')),
    CONSTRAINT [CK_PlanTimings_Times] CHECK (ISJSON([Times],OBJECT)=1)
);

GO
IF OBJECT_ID(N'PlanningInternal.OwnerPolicy') IS NOT NULL AND NOT EXISTS(SELECT 1 FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy') AND target_object_id=OBJECT_ID(N'Planning.PlanTimings'))
EXEC(N'ALTER SECURITY POLICY [PlanningInternal].[OwnerPolicy]
ADD FILTER PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanTimings],
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanTimings] AFTER INSERT,
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanTimings] AFTER UPDATE;');

GO
IF OBJECT_ID(N'Planning.PlanCompletions',N'U') IS NULL
CREATE TABLE [Planning].[PlanCompletions]
(
    [OwnerId] UNIQUEIDENTIFIER NOT NULL CONSTRAINT [DF_PlanCompletions_Owner] DEFAULT CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
    [Kind] CHAR(1) NOT NULL,
    [Id] INT NOT NULL,
    [Origin] DATE NOT NULL,
    [Path] NVARCHAR(800) NOT NULL,
    [CompletedAtUtc] DATETIME2(3) NOT NULL CONSTRAINT [DF_PlanCompletions_At] DEFAULT SYSUTCDATETIME(),
    [Sequence] BIGINT IDENTITY NOT NULL,
    CONSTRAINT [PK_PlanCompletions] PRIMARY KEY ([Sequence]),
    CONSTRAINT [UQ_PlanCompletions_Item] UNIQUE NONCLUSTERED ([OwnerId],[Kind],[Id],[Origin],[Path]),
    CONSTRAINT [CK_PlanCompletions_Kind] CHECK ([Kind] IN ('R','E'))
);

GO
IF OBJECT_ID(N'PlanningInternal.OwnerPolicy') IS NOT NULL AND NOT EXISTS(SELECT 1 FROM sys.security_predicates WHERE object_id=OBJECT_ID(N'PlanningInternal.OwnerPolicy') AND target_object_id=OBJECT_ID(N'Planning.PlanCompletions'))
EXEC(N'ALTER SECURITY POLICY [PlanningInternal].[OwnerPolicy]
ADD FILTER PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanCompletions],
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanCompletions] AFTER INSERT,
ADD BLOCK PREDICATE [PlanningInternal].[OwnerPredicate]([OwnerId]) ON [Planning].[PlanCompletions] AFTER UPDATE;');

GO
-- Also accepts databases used to preview the initial version of this upgrade.
IF EXISTS(SELECT 1 FROM sys.indexes i JOIN sys.index_columns ic ON ic.object_id=i.object_id AND ic.index_id=i.index_id
    JOIN sys.columns c ON c.object_id=ic.object_id AND c.column_id=ic.column_id
    WHERE i.object_id=OBJECT_ID(N'Planning.PlanCompletions') AND i.is_primary_key=1 AND c.name=N'OwnerId')
BEGIN
    ALTER TABLE [Planning].[PlanCompletions] DROP CONSTRAINT [PK_PlanCompletions];
    ALTER TABLE [Planning].[PlanCompletions] ADD CONSTRAINT [PK_PlanCompletions] PRIMARY KEY ([Sequence]);
    ALTER TABLE [Planning].[PlanCompletions] ADD CONSTRAINT [UQ_PlanCompletions_Item] UNIQUE NONCLUSTERED ([OwnerId],[Kind],[Id],[Origin],[Path]);
END;

GO
IF COL_LENGTH(N'Planning.PlannerEntryItems',N'CompletedAtUtc') IS NULL ALTER TABLE [Planning].[PlannerEntryItems] ADD [CompletedAtUtc] DATETIME2(3) NULL;

GO
IF COL_LENGTH(N'Planning.PlannerEntryProgress',N'CompletedAtUtc') IS NULL ALTER TABLE [Planning].[PlannerEntryProgress] ADD [CompletedAtUtc] DATETIME2(3) NULL;

GO
IF COL_LENGTH(N'Planning.Workouts',N'CompletedAtUtc') IS NULL ALTER TABLE [Planning].[Workouts] ADD [CompletedAtUtc] DATETIME2(3) NULL;

GO
CREATE OR ALTER PROCEDURE [Planning].[CheckPlanItem] @Kind CHAR(1),@Id INT,@Origin DATE,@Path NVARCHAR(800),@Selected BIT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Kind NOT IN ('R','E') OR LEN(@Path)=0 OR @Selected IS NULL
            OR (@Kind='R' AND NOT EXISTS(SELECT 1 FROM [Planning].[Routines] WHERE Id=@Id))
            OR (@Kind='E' AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id))
            THROW 51600,'This plan no longer exists.',1;
        DELETE FROM [Planning].[PlanCompletions] WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND Path=@Path AND @Selected=0;
        IF @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] WHERE Kind=@Kind AND Id=@Id AND Origin=@Origin AND Path=@Path)
            INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path) VALUES(@Kind,@Id,@Origin,@Path);
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[GetPlanState]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT (SELECT JSON_QUERY(COALESCE((SELECT Kind,Id,Version,JSON_QUERY(Times) Times FROM [Planning].[PlanTimings] FOR JSON PATH),N'[]')) Timings,
        JSON_QUERY(COALESCE((SELECT Kind,Id,Origin,Path,CompletedAtUtc,Sequence FROM [Planning].[PlanCompletions] FOR JSON PATH),N'[]')) Completions,
        JSON_QUERY(COALESCE((SELECT Id,LinkedRoutineId RoutineId,LocalDate [Date],CONVERT(BIT,CASE WHEN IsFinalized=1 AND COALESCE(CompletedAtUtc,FinishedAtUtc) IS NOT NULL THEN 1 ELSE 0 END) IsFinalized,COALESCE(CompletedAtUtc,FinishedAtUtc) FinishedAtUtc FROM [Planning].[Workouts] WHERE LinkedRoutineId IS NOT NULL ORDER BY CreatedOnUtc DESC,Id DESC FOR JSON PATH),N'[]')) Workouts
        FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[OpenPlanWorkout] @RoutineId INT,@Date DATE
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Id INT,@Capped BIT,@Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
        SELECT TOP(1) @Id=Id FROM [Planning].[Workouts] WHERE LinkedRoutineId=@RoutineId AND LocalDate=@Date ORDER BY CreatedOnUtc DESC,Id DESC;
        IF @Id IS NULL
        BEGIN
            IF @Date<>@Today THROW 51500,'New workout logs can only be created for today. No session was found for that day.',1;
            DECLARE @Token UNIQUEIDENTIFIER=NEWID();
            EXEC [Planning].[CreateWorkout] @CreationToken=@Token,@TimeZoneId=N'Europe/London',@LocalDate=@Date,@SourceRoutineId=@RoutineId,@Id=@Id OUTPUT,@TemplateCapped=@Capped OUTPUT;
        END
        SELECT @Id;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[SavePlanTiming] @Kind CHAR(1),@Id INT,@ExpectedVersion BINARY(8)=NULL,@SourceVersion BINARY(8),@Times NVARCHAR(MAX),@Orders NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Version BINARY(8),@Current BINARY(8),@Owner UNIQUEIDENTIFIER=CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId'));
        SELECT @Version=Version FROM [Planning].[PlanTimings] WHERE Kind=@Kind AND Id=@Id;
        IF @Kind='R' SELECT @Current=Version FROM [Planning].[Routines] WHERE Id=@Id;
        IF @Kind='E' SELECT @Current=Version FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        IF @Current IS NULL THROW 51603,'This plan no longer exists.',1;
        IF @Current<>@SourceVersion OR (@Version IS NULL AND @ExpectedVersion IS NOT NULL) OR (@Version IS NOT NULL AND (@ExpectedVersion IS NULL OR @Version<>@ExpectedVersion)) THROW 51601,'This plan has changed. Reload before editing.',1;
        IF ISJSON(@Times,OBJECT)<>1 OR ISJSON(@Orders,ARRAY)<>1 OR EXISTS(SELECT 1 FROM OPENJSON(@Times) WHERE TRY_CONVERT(INT,value) IS NULL OR TRY_CONVERT(INT,value) NOT BETWEEN 0 AND 44639) THROW 51600,'Choose valid item times.',1;
        DECLARE @Parent NVARCHAR(80),@Keys NVARCHAR(MAX),@ParentId INT,@Resolved INT;
        DECLARE parents CURSOR LOCAL FAST_FORWARD FOR SELECT Parent,Keys FROM OPENJSON(@Orders) WITH (Parent NVARCHAR(80) '$.parent',Keys NVARCHAR(MAX) '$.keys' AS JSON);
        OPEN parents; FETCH NEXT FROM parents INTO @Parent,@Keys;
        WHILE @@FETCH_STATUS=0
        BEGIN
            IF @Kind='R'
            BEGIN
                DECLARE @Order [Planning].[ItemPositionList];
                DELETE @Order;
                INSERT @Order(Id,Position) SELECT CONVERT(INT,SUBSTRING(value,2,30)),CONVERT(INT,[key])+1 FROM OPENJSON(@Keys);
                IF @Parent=N'root' EXEC [Planning].[ReorderRoutineItems] @ParentRoutineId=@Id,@Order=@Order;
                ELSE
                BEGIN
                    SET @ParentId=NULL;
                    IF LEFT(@Parent,1)='r' SELECT @ParentId=ContainerId FROM [Planning].[RoutineItems] WHERE Id=TRY_CONVERT(INT,SUBSTRING(@Parent,2,30)) AND ParentRoutineId=@Id;
                    IF LEFT(@Parent,1)='c' SELECT @ParentId=ContainerId FROM [Planning].[ContainerItems] WHERE Id=TRY_CONVERT(INT,SUBSTRING(@Parent,2,30));
                    SET @Resolved=NULL;
                    IF @ParentId IS NOT NULL EXEC [PlanningInternal].[ResolveOwningRoutineId] @ContainerId=@ParentId,@RoutineId=@Resolved OUTPUT;
                    IF @ParentId IS NULL OR @Resolved<>@Id THROW 51600,'Choose a container in this routine.',1;
                    EXEC [Planning].[ReorderContainerItems] @ParentContainerId=@ParentId,@Order=@Order;
                END
            END
            ELSE
            BEGIN
                IF @Parent<>N'root' THROW 51600,'To-dos can move only within their list.',1;
                DECLARE @List TABLE(Id UNIQUEIDENTIFIER PRIMARY KEY,Position INT UNIQUE);
                DELETE @List;
                INSERT @List SELECT CONVERT(UNIQUEIDENTIFIER,SUBSTRING(value,2,80)),CONVERT(INT,[key])+1 FROM OPENJSON(@Keys);
                IF (SELECT COUNT(*) FROM @List)<>(SELECT COUNT(*) FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id) OR EXISTS(SELECT 1 FROM @List l WHERE NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id AND i.Id=l.Id)) THROW 51600,'Reload the list before reordering.',1;
                UPDATE [Planning].[PlannerEntryItems] SET Position=Position+10000 WHERE EntryId=@Id;
                UPDATE i SET Position=l.Position FROM [Planning].[PlannerEntryItems] i JOIN @List l ON l.Id=i.Id WHERE i.EntryId=@Id;
                UPDATE [Planning].[PlannerEntries] SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
            END
            FETCH NEXT FROM parents INTO @Parent,@Keys;
        END
        CLOSE parents; DEALLOCATE parents;
        IF @Version IS NULL INSERT [Planning].[PlanTimings](Kind,Id,Times) VALUES(@Kind,@Id,@Times);
        ELSE UPDATE [Planning].[PlanTimings] SET Times=@Times WHERE Kind=@Kind AND Id=@Id;
        IF @Kind='R' UPDATE [Planning].[Routines] SET ModifiedOn=SYSUTCDATETIME() WHERE Id=@Id;
        IF @Kind='E' AND EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id AND SameTimeEveryDay=1 AND [Type]<>'P')
            UPDATE [Planning].[PlannerEntries] SET [Time]=CASE WHEN JSON_VALUE(@Times,'$.root') IS NULL THEN NULL ELSE DATEADD(MINUTE,CONVERT(INT,JSON_VALUE(@Times,'$.root'))%1440,CONVERT(TIME(0),'00:00')) END WHERE Id=@Id;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[GetPlannerData] @Id INT=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntries] WHERE Id=@Id) THROW 51603,'This entry no longer exists.',1;
        DECLARE @Now DATETIME2=CONVERT(DATETIME2,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
        -- Only ticked items need rows. Superseded progress is discarded lazily,
        -- so opening a calendar never materialises years of occurrences.
        DELETE p FROM [Planning].[PlannerEntryProgress] p JOIN [Planning].[PlannerEntries] e ON e.Id=p.EntryId
        WHERE (@Id IS NULL OR e.Id=@Id) AND (p.[Date]<=e.CompletedThroughDate OR p.[Date]<[PlanningInternal].[LatestEntryOccurrence](e.Id,@Now));
        DELETE p FROM [Planning].[PlanCompletions] p JOIN [Planning].[PlannerEntries] e ON e.Id=p.Id
        WHERE p.Kind='E' AND e.[Type] IN ('R','T') AND e.IsScheduled=1 AND (@Id IS NULL OR e.Id=@Id)
            AND p.Origin<[PlanningInternal].[LatestEntryOccurrence](e.Id,@Now);
        SELECT (
            SELECT JSON_QUERY((SELECT s.BankHolidaysAreDaysOff,s.BankHolidayRegion,s.WorkWeekMask,s.Version,
                (SELECT LastSuccessUtc FROM [Planning].[BankHolidaySync] WHERE Id=1) BankHolidaysLastUpdatedUtc,
                (SELECT MAX(YEAR([Date])) FROM [Planning].[BankHolidays] WHERE Region=s.BankHolidayRegion) BankHolidayThroughYear
                FROM [Planning].[PlannerSettings] s WHERE Id=1 FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES)) Settings,
            JSON_QUERY(COALESCE((SELECT [Date],ManualHoliday,WorkdayOverride FROM [Planning].[CalendarDayOverrides] FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) DayOverrides,
            JSON_QUERY(COALESCE((SELECT b.[Date],b.[Name] FROM [Planning].[BankHolidays] b JOIN [Planning].[PlannerSettings] s ON s.BankHolidayRegion=b.Region FOR JSON PATH),N'[]')) BankHolidays,
            JSON_QUERY(COALESCE((SELECT e.*,
                JSON_QUERY(COALESCE((SELECT Id,[Text],Position,IsChecked,CompletedAtUtc FROM [Planning].[PlannerEntryItems] WHERE EntryId=e.Id ORDER BY Position FOR JSON PATH),N'[]')) Items,
                JSON_QUERY(COALESCE((SELECT Weekday,[Start],[End] FROM [Planning].[PlannerEntryTimes] WHERE EntryId=e.Id ORDER BY Weekday FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Times,
                JSON_QUERY(COALESCE((SELECT [Date],IsIncluded FROM [Planning].[PlannerEntryDates] WHERE EntryId=e.Id ORDER BY [Date] FOR JSON PATH),N'[]')) Dates,
                JSON_QUERY(COALESCE((SELECT [Date],ItemId,CompletedAtUtc FROM [Planning].[PlannerEntryProgress] WHERE EntryId=e.Id FOR JSON PATH),N'[]')) Progress,
                JSON_QUERY(COALESCE((SELECT [Date],IsFulfilled FROM [Planning].[EntryOutcomes] WHERE EntryId=e.Id FOR JSON PATH),N'[]')) Outcomes
                FROM [Planning].[PlannerEntries] e WHERE @Id IS NULL OR e.Id=@Id ORDER BY e.ModifiedOnUtc DESC,e.Id DESC FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Entries
            FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES
        );
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;


GO
CREATE OR ALTER PROCEDURE [Planning].[SavePlannerEntry]
    @Id INT=NULL OUTPUT, @CreationToken UNIQUEIDENTIFIER=NULL,
    @ExpectedVersion BINARY(8)=NULL, @CalendarVersion BINARY(8), @Definition NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Id IS NULL
        BEGIN
            SELECT @Id=Id FROM [Planning].[PlannerEntries] WHERE CreationToken=@CreationToken;
            IF @Id IS NOT NULL BEGIN COMMIT TRANSACTION; RETURN; END;
            IF @CreationToken IS NULL THROW 51600,'A creation token is required.',1;
        END;
        IF @CalendarVersion IS NULL OR @CalendarVersion<>(SELECT Version FROM [Planning].[PlannerSettings] WHERE Id=1)
            THROW 51601,'Calendar settings changed. Reload before saving.',1;
        DECLARE @OldType CHAR(1),@OldDate DATE,@OldStart DATE,@OldScheduled BIT,@Version BINARY(8),@Completed DATETIME2(3);
        IF @Id IS NOT NULL
        BEGIN
            SELECT @OldType=[Type],@OldDate=[Date],@OldStart=IntervalStartDate,@OldScheduled=IsScheduled,@Version=Version,@Completed=CompletedAtUtc FROM [Planning].[PlannerEntries] WHERE Id=@Id;
            IF @Version IS NULL THROW 51603,'This entry no longer exists.',1;
            IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version THROW 51601,'This entry changed. Reload before saving.',1;
            IF @OldType IN ('S','O') AND @Completed IS NOT NULL THROW 51602,'Completed to-dos are locked.',1;
        END;
        IF ISJSON(@Definition)<>1 THROW 51600,'Provide an entry definition.',1;
        DECLARE @Title NVARCHAR(150),@Type CHAR(1),@Date DATE,@Time TIME(0),@End TIME(0),@Recurring BIT,@Scheduled BIT,
            @Kind CHAR(1),@Mask TINYINT,@Mode CHAR(1),@Same BIT,@Location NVARCHAR(250),@Attendees NVARCHAR(1000),
            @AllDay BIT,@Every INT,@Unit CHAR(1),@Start DATE;
        SELECT @Title=LTRIM(RTRIM(Title)),@Type=[Type],@Date=[Date],@Time=[Time],@End=EndTime,@Recurring=IsRecurring,@Scheduled=IsScheduled,
            @Kind=DayKind,@Mask=WeekdayMask,@Mode=WeekdayMode,@Same=SameTimeEveryDay,@Location=Location,@Attendees=Attendees,
            @AllDay=COALESCE(IsAllDay,0),@Every=IntervalEvery,@Unit=IntervalUnit,@Start=IntervalStartDate
        FROM OPENJSON(@Definition) WITH (Title NVARCHAR(150) '$.title',[Type] CHAR(1) '$.type',[Date] DATE '$.date',[Time] TIME(0) '$.time',
            EndTime TIME(0) '$.endTime',IsRecurring BIT '$.isRecurring',IsScheduled BIT '$.isScheduled',DayKind CHAR(1) '$.dayKind',
            WeekdayMask TINYINT '$.weekdayMask',WeekdayMode CHAR(1) '$.weekdayMode',SameTimeEveryDay BIT '$.sameTimeEveryDay',Location NVARCHAR(250) '$.location',Attendees NVARCHAR(1000) '$.attendees',
            IsAllDay BIT '$.isAllDay',IntervalEvery INT '$.intervalEvery',IntervalUnit CHAR(1) '$.intervalUnit',IntervalStartDate DATE '$.intervalStartDate');
        DECLARE @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@Max DATE;
        SET @Max=EOMONTH(DATEADD(MONTH,24,@Today));
        IF (@Every IS NOT NULL OR @Unit IS NOT NULL OR @Start IS NOT NULL) AND
            (@Every IS NULL OR @Every NOT BETWEEN 1 AND 999 OR @Unit IS NULL OR @Unit NOT IN ('D','W','M','Y') OR @Start IS NULL OR @Start>@Max
             OR (@Start<@Today AND (@OldStart IS NULL OR @Start<>@OldStart)) OR @Type NOT IN ('R','T') OR @Recurring<>1
             OR @Kind IS NOT NULL OR @Mask IS NOT NULL OR @Mode IS NOT NULL)
            THROW 51600,'Choose a valid interval and start date instead of weekday or category rules.',1;
        IF @AllDay=1 AND (@Type<>'A' OR @Time IS NOT NULL OR @End IS NOT NULL OR @Same<>1)
            THROW 51600,'All-day appointments do not have times.',1;
        IF @Type IS NULL OR @Type NOT IN ('S','O','R','P','T','A') OR (@OldType IS NOT NULL AND @OldType<>@Type)
            OR @Title IS NULL OR LEN(@Title)=0 OR LEN(JSON_VALUE(@Definition,'$.title'))>150
            OR LEN(JSON_VALUE(@Definition,'$.location'))>250 OR LEN(JSON_VALUE(@Definition,'$.attendees'))>1000
            OR @Recurring IS NULL OR @Scheduled IS NULL OR @Same IS NULL
            THROW 51600,'Choose a valid type and title.',1;
        IF (@Type IN ('S','O','P') AND @Recurring<>0) OR (@Type IN ('R','T') AND @Recurring<>1)
            OR (@Type='P' AND (@Scheduled<>0 OR @Date IS NOT NULL OR @Time IS NOT NULL OR @End IS NOT NULL))
            OR (@Recurring=1 AND @Date IS NOT NULL)
            OR (@Type IN ('S','O') AND @Date IS NULL)
            OR (@Type='A' AND @Recurring=0 AND @Date IS NULL)
            OR (@Date IS NOT NULL AND (@Date>@Max OR (@Date<@Today AND (@OldDate IS NULL OR @Date<>@OldDate))))
            OR (@Kind IS NOT NULL AND @Kind NOT IN ('W','H')) OR (@Mask IS NOT NULL AND @Mask NOT BETWEEN 1 AND 127)
            OR (@Kind IS NOT NULL AND @Mask IS NOT NULL AND (@Mode IS NULL OR @Mode NOT IN ('O','A')))
            OR ((@Kind IS NULL OR @Mask IS NULL) AND @Mode IS NOT NULL)
            OR (@Recurring=0 AND (@Kind IS NOT NULL OR @Mask IS NOT NULL OR @Mode IS NOT NULL))
            OR (@Scheduled=1 AND @Recurring=1 AND @Every IS NULL AND @Kind IS NULL AND @Mask IS NULL AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND IsIncluded=1))
            THROW 51600,'Choose valid dates and a recurrence rule.',1;
        IF (@Type<>'A' AND (@Location IS NOT NULL OR @Attendees IS NOT NULL OR @End IS NOT NULL))
            OR (@Same=0 AND (@Recurring=0 OR @Type NOT IN ('A','T','R')))
            OR (@Type='A' AND @AllDay=0 AND @Same=1 AND (@Time IS NULL OR @End IS NULL OR @Time=@End))
            THROW 51600,'Provide valid appointment times and details.',1;
        DECLARE @Items TABLE(Id UNIQUEIDENTIFIER,[Text] NVARCHAR(300),Position INT,IsChecked BIT,CompletedAtUtc DATETIME2(3));
        INSERT @Items SELECT j.Id,LTRIM(RTRIM(j.[Text])),CONVERT(INT,a.[key])+1,COALESCE(old.IsChecked,0),old.CompletedAtUtc
        FROM OPENJSON(@Definition,'$.items') a
        CROSS APPLY OPENJSON(a.value) WITH (Id UNIQUEIDENTIFIER '$.id',[Text] NVARCHAR(300) '$.text') j
        LEFT JOIN [Planning].[PlannerEntryItems] old ON old.EntryId=@Id AND old.Id=j.Id;
        IF (SELECT COUNT(*) FROM @Items)>200 OR (@Type IN ('S','T','A') AND EXISTS(SELECT 1 FROM @Items))
            OR EXISTS(SELECT 1 FROM @Items WHERE Id IS NULL OR Id='00000000-0000-0000-0000-000000000000' OR [Text] IS NULL OR LEN([Text])=0)
            OR EXISTS(SELECT Id FROM @Items GROUP BY Id HAVING COUNT(*)>1)
            OR EXISTS(SELECT 1 FROM OPENJSON(@Definition,'$.items') WHERE LEN(JSON_VALUE(value,'$.text'))>300)
            THROW 51600,'Use distinct item IDs and text up to 300 characters.',1;
        DECLARE @Times TABLE(Weekday INT,[Start] TIME(0),[End] TIME(0));
        IF @Type='O' AND @Id IS NOT NULL AND EXISTS(SELECT 1 FROM @Items) AND NOT EXISTS(SELECT 1 FROM @Items WHERE IsChecked=0)
            THROW 51600,'Complete the list using its confirmation before removing the last unfinished item.',1;
        INSERT @Times SELECT Weekday,[Start],[End] FROM OPENJSON(@Definition,'$.times') WITH (Weekday INT '$.weekday',[Start] TIME(0) '$.start',[End] TIME(0) '$.end');
        IF (@Same=1 AND EXISTS(SELECT 1 FROM @Times)) OR (@Same=0 AND (SELECT COUNT(*) FROM @Times)<>7)
            OR EXISTS(SELECT 1 FROM @Times WHERE Weekday IS NULL OR Weekday NOT BETWEEN 0 AND 6 OR [Start] IS NULL OR (@Type='A' AND ([End] IS NULL OR [End]=[Start])) OR (@Type IN ('T','R') AND [End] IS NOT NULL))
            OR EXISTS(SELECT Weekday FROM @Times GROUP BY Weekday HAVING COUNT(*)>1)
            THROW 51600,'Provide one valid time for each weekday.',1;
        IF @Id IS NULL
        BEGIN
            INSERT [Planning].[PlannerEntries](CreationToken,[Type],Title,CreatedDate,[Date],[Time],EndTime,IsRecurring,IsScheduled,DayKind,WeekdayMask,WeekdayMode,SameTimeEveryDay,Location,Attendees,IsAllDay,IntervalEvery,IntervalUnit,IntervalStartDate)
            VALUES(@CreationToken,@Type,@Title,@Today,@Date,@Time,@End,@Recurring,@Scheduled,@Kind,@Mask,@Mode,@Same,@Location,@Attendees,@AllDay,@Every,@Unit,@Start);
            SET @Id=CONVERT(INT,SCOPE_IDENTITY());
        END
        ELSE
            UPDATE [Planning].[PlannerEntries] SET Title=@Title,[Date]=@Date,[Time]=@Time,EndTime=@End,IsRecurring=@Recurring,IsScheduled=@Scheduled,
                DayKind=@Kind,WeekdayMask=@Mask,WeekdayMode=@Mode,SameTimeEveryDay=@Same,Location=@Location,Attendees=@Attendees,ModifiedOnUtc=SYSUTCDATETIME(),
                IsAllDay=@AllDay,IntervalEvery=@Every,IntervalUnit=@Unit,IntervalStartDate=@Start
            WHERE Id=@Id;
        -- Preserve checked items by identity across renames and reordering.
        DECLARE @Progress TABLE([Date] DATE,ItemId UNIQUEIDENTIFIER,CompletedAtUtc DATETIME2(3));
        INSERT @Progress SELECT [Date],ItemId,CompletedAtUtc FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND ItemId IN (SELECT Id FROM @Items);
        DELETE FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id;
        INSERT [Planning].[PlannerEntryItems] ([EntryId],[Id],[Text],[Position],[IsChecked],[CompletedAtUtc]) SELECT @Id,Id,[Text],Position,IsChecked,CompletedAtUtc FROM @Items;
        INSERT [Planning].[PlannerEntryProgress] ([EntryId],[Date],[ItemId],[CompletedAtUtc]) SELECT @Id,[Date],ItemId,CompletedAtUtc FROM @Progress;
        DELETE FROM [Planning].[PlannerEntryTimes] WHERE EntryId=@Id;
        INSERT [Planning].[PlannerEntryTimes] ([EntryId],[Weekday],[Start],[End]) SELECT @Id,Weekday,[Start],[End] FROM @Times;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;

GO
CREATE OR ALTER PROCEDURE [Planning].[ApplyPlannerEntryAction]
    @Id INT,@ExpectedVersion BINARY(8),@CalendarVersion BINARY(8),@Action NVARCHAR(30),
    @Date DATE=NULL,@ItemId UNIQUEIDENTIFIER=NULL,@Selected BIT=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Type CHAR(1),@Version BINARY(8),@Scheduled BIT,@Recurring BIT,@Completed DATETIME2(3),@Through DATE,@Fixed DATE;
        SELECT @Type=[Type],@Version=Version,@Scheduled=IsScheduled,@Recurring=IsRecurring,@Completed=CompletedAtUtc,@Through=CompletedThroughDate,@Fixed=[Date]
        FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        IF @Version IS NULL THROW 51603,'This entry no longer exists.',1;
        IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version OR @CalendarVersion IS NULL OR @CalendarVersion<>(SELECT Version FROM [Planning].[PlannerSettings] WHERE Id=1)
            THROW 51601,'This entry or the calendar changed. Reload before saving.',1;
        DECLARE @Now DATETIME2=CONVERT(DATETIME2,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@Today DATE,@Max DATE,@Latest DATE;
        SET @Today=CONVERT(DATE,@Now); SET @Max=EOMONTH(DATEADD(MONTH,24,@Today));
        SET @Latest=[PlanningInternal].[LatestEntryOccurrence](@Id,@Now);
        IF @Action IN ('Check','Complete')
        BEGIN
            IF @Type='A' THROW 51600,'Appointments finish automatically.',1;
            IF @Type='T' AND @Scheduled=0 THROW 51600,'Schedule this task before completing an occurrence.',1;
            IF @Type IN ('R','T') AND @Scheduled=1
            BEGIN
                IF @Date IS NULL OR @Date>@Max OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0 THROW 51600,'Choose a scheduled occurrence.',1;
                IF @Date<@Latest OR @Date<=@Through THROW 51602,'This occurrence is inactive and locked.',1;
            END
            ELSE IF @Completed IS NOT NULL AND @Type<>'P' THROW 51602,'This to-do is complete and locked.',1;
            IF @Action='Check'
            BEGIN
                IF @Type NOT IN ('O','R','P') OR @Selected IS NULL OR NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id AND Id=@ItemId)
                    THROW 51600,'Choose a list item.',1;
                IF @Type='R' AND @Scheduled=1
                BEGIN
                    IF @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id AND Id<>@ItemId
                        AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryProgress] p WHERE p.EntryId=@Id AND p.[Date]=@Date AND p.ItemId=i.Id))
                        THROW 51600,'Confirm completion of the whole list.',1;
                    DELETE FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND [Date]=@Date AND ItemId=@ItemId;
                    IF @Selected=1 INSERT [Planning].[PlannerEntryProgress] ([EntryId],[Date],[ItemId],[CompletedAtUtc]) VALUES(@Id,@Date,@ItemId,SYSUTCDATETIME());
                END
                ELSE
                BEGIN
                    IF @Type<>'P' AND @Selected=1 AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id AND Id<>@ItemId AND IsChecked=0)
                        THROW 51600,'Confirm completion of the whole list.',1;
                    UPDATE [Planning].[PlannerEntryItems] SET IsChecked=@Selected,CompletedAtUtc=CASE WHEN @Selected=1 THEN COALESCE(CompletedAtUtc,SYSUTCDATETIME()) END WHERE EntryId=@Id AND Id=@ItemId;
                END;
            END
            ELSE
            BEGIN
                IF @Type='P' THROW 51600,'Tick permanent list items individually.',1;
                IF @Type IN ('O','R') AND NOT EXISTS(SELECT 1 FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id) THROW 51600,'Add an item before completing this list.',1;
                IF @Type IN ('R','T') AND @Scheduled=1
                BEGIN
                    DELETE [Planning].[EntryOutcomes] WHERE EntryId=@Id AND [Date]=@Date;
                    INSERT [Planning].[EntryOutcomes](EntryId,[Date],IsFulfilled) VALUES(@Id,@Date,1);
                    UPDATE [Planning].[PlannerEntries] SET CompletedThroughDate=@Date,
                        CompletedSnapshot=CASE WHEN @Type='R' THEN (SELECT Title,CONVERT(CHAR(5),[Time],108) [Time],SameTimeEveryDay,
                            JSON_QUERY(COALESCE((SELECT Times FROM [Planning].[PlanTimings] WHERE Kind='E' AND Id=@Id),N'{}')) PlanTimes,
                            JSON_QUERY((SELECT Weekday,CONVERT(CHAR(5),[Start],108) Start,CONVERT(CHAR(5),[End],108) [End] FROM [Planning].[PlannerEntryTimes] WHERE EntryId=@Id FOR JSON PATH)) Times,
                            JSON_QUERY((SELECT Id,[Text],Position,CAST(1 AS BIT) AS IsChecked,COALESCE((SELECT p.CompletedAtUtc FROM [Planning].[PlannerEntryProgress] p WHERE p.EntryId=@Id AND p.[Date]=@Date AND p.ItemId=Id),SYSUTCDATETIME()) CompletedAtUtc FROM [Planning].[PlannerEntryItems] WHERE EntryId=@Id ORDER BY Position FOR JSON PATH)) AS Items
                            FROM [Planning].[PlannerEntries] WHERE Id=@Id FOR JSON PATH,WITHOUT_ARRAY_WRAPPER) END
                    WHERE Id=@Id;
                    DELETE FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id AND [Date]<=@Date;
                END
                ELSE
                BEGIN
                    UPDATE [Planning].[PlannerEntries] SET CompletedAtUtc=SYSUTCDATETIME() WHERE Id=@Id;
                    UPDATE [Planning].[PlannerEntryItems] SET IsChecked=1,CompletedAtUtc=COALESCE(CompletedAtUtc,SYSUTCDATETIME()) WHERE EntryId=@Id;
                END;
            END;
        END
        ELSE IF @Action='Attend'
        BEGIN
            IF @Type<>'A' OR @Selected IS NULL OR @Date IS NULL OR @Date>@Today OR @Date<DATEADD(DAY,-5,@Today) OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0
                THROW 51600,'Attendance can be recorded for today and the previous five days only.',1;
            DELETE [Planning].[EntryOutcomes] WHERE EntryId=@Id AND [Date]=@Date;
            INSERT [Planning].[EntryOutcomes](EntryId,[Date],IsFulfilled) VALUES(@Id,@Date,@Selected);
        END
        ELSE IF @Action='Reuse'
        BEGIN
            IF @Type<>'R' OR @Scheduled=1 THROW 51600,'Only unassigned reusable lists can be restarted manually.',1;
            UPDATE [Planning].[PlannerEntries] SET CompletedAtUtc=NULL WHERE Id=@Id;
            UPDATE [Planning].[PlannerEntryItems] SET IsChecked=0,CompletedAtUtc=NULL WHERE EntryId=@Id;
        END
        ELSE IF @Action='RemoveSchedule'
        BEGIN
            IF @Type='P' THROW 51600,'Permanent lists do not have a schedule.',1;
            UPDATE [Planning].[PlannerEntries] SET IsScheduled=0 WHERE Id=@Id;
            DELETE FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id;
            DELETE FROM [Planning].[PlannerEntryProgress] WHERE EntryId=@Id;
        END
        ELSE IF @Action='HideOccurrence'
        BEGIN
            -- Removing a calendar placement never changes locked checklist content.
            IF @Type='P' OR @Date IS NULL OR @Date>@Max OR [PlanningInternal].[EntryOccursOn](@Id,@Date)=0
                THROW 51600,'Choose an existing scheduled occurrence.',1;
            IF @Recurring=1
            BEGIN
                DELETE FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND [Date]=@Date;
                INSERT [Planning].[PlannerEntryDates] ([EntryId],[Date],[IsIncluded]) VALUES(@Id,@Date,0);
            END
            ELSE UPDATE [Planning].[PlannerEntries] SET IsScheduled=0 WHERE Id=@Id;
        END
        ELSE IF @Action='Date'
        BEGIN
            IF @Type='P' OR @Date IS NULL OR @Date<@Today OR @Date>@Max OR (@Completed IS NOT NULL AND @Type IN ('S','O'))
                THROW 51600,'Choose an editable date within the next 24 months.',1;
            IF @Recurring=1
            BEGIN
                IF @Date<=@Through THROW 51602,'Completed occurrences are locked.',1;
                DELETE FROM [Planning].[PlannerEntryDates] WHERE EntryId=@Id AND [Date]=@Date;
                IF @Selected IS NOT NULL INSERT [Planning].[PlannerEntryDates] ([EntryId],[Date],[IsIncluded]) VALUES(@Id,@Date,@Selected);
                IF @Selected=1 UPDATE [Planning].[PlannerEntries] SET IsScheduled=1 WHERE Id=@Id;
            END
            ELSE
            BEGIN
                IF @Selected IS NULL THROW 51600,'Choose whether to show this date.',1;
                UPDATE [Planning].[PlannerEntries] SET [Date]=@Date,IsScheduled=@Selected WHERE Id=@Id;
            END;
        END
        ELSE IF @Action='Delete'
        BEGIN
            IF @Type NOT IN ('A','T') THROW 51600,'Only appointments and tasks are removed through this control.',1;
            DELETE FROM [Planning].[PlanTimings] WHERE Kind='E' AND Id=@Id;
            DELETE FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id;
            DELETE FROM [Planning].[PlannerEntries] WHERE Id=@Id;
        END
        ELSE THROW 51600,'Choose a supported action.',1;
        -- Record click order in the same transaction as the checklist update,
        -- including checks made outside Day Plan.
        IF @Action IN ('Check','Complete','Attend')
        BEGIN
            DECLARE @Origin DATE=COALESCE(@Date,@Fixed,@Today),@Path NVARCHAR(800)=CASE WHEN @Action='Check' THEN N'root/i'+LOWER(CONVERT(NVARCHAR(36),@ItemId)) ELSE N'root' END;
            IF @Selected=0 DELETE FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id AND Origin=@Origin AND Path=@Path;
            ELSE IF NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] WHERE Kind='E' AND Id=@Id AND Origin=@Origin AND Path=@Path)
                INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path) VALUES('E',@Id,@Origin,@Path);
            IF @Action='Complete' AND @Type IN ('O','R')
                INSERT [Planning].[PlanCompletions](Kind,Id,Origin,Path)
                SELECT 'E',@Id,@Origin,N'root/i'+LOWER(CONVERT(NVARCHAR(36),i.Id)) FROM [Planning].[PlannerEntryItems] i WHERE EntryId=@Id
                AND NOT EXISTS(SELECT 1 FROM [Planning].[PlanCompletions] p WHERE Kind='E' AND p.Id=@Id AND Origin=@Origin AND Path=N'root/i'+LOWER(CONVERT(NVARCHAR(36),i.Id)));
        END
        UPDATE [Planning].[PlannerEntries] SET ModifiedOnUtc=SYSUTCDATETIME() WHERE Id=@Id;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;

GO
/*
Purpose:
    Deletes a routine, all content it owns, and every incoming reference to it.
Ownership semantics:
    Owned root steps and the complete owned container/step subtree are deleted.
    Outgoing routine-reference rows are deleted but their target routines remain.
    Incoming RoutineItems/ContainerItems links are removed before the routine row.
Safety:
    The graph lock serialises topology changes; the transaction makes collection
    and deletion atomic. Placement rows are removed before FK-protected content.
*/
CREATE OR ALTER PROCEDURE [Planning].[DeleteRoutine]
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        IF NOT EXISTS
        (
            SELECT 1
            FROM [Planning].[Routines]
            WHERE [Id] = @Id
        )
        BEGIN
            THROW 51101, 'The requested routine was not found.', 1;
        END;

        DECLARE @Containers TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        DECLARE @Steps TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        INSERT INTO @Containers ([Id])
        SELECT [ContainerId]
        FROM [Planning].[RoutineItems]
        WHERE [ParentRoutineId] = @Id
          AND [ContainerId] IS NOT NULL;

        WHILE 1 = 1
        BEGIN
            INSERT INTO @Containers ([Id])
            SELECT DISTINCT [item].[ContainerId]
            FROM [Planning].[ContainerItems] AS [item]
            INNER JOIN @Containers AS [parent]
                ON [parent].[Id] = [item].[ParentContainerId]
            WHERE [item].[ContainerId] IS NOT NULL
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @Containers AS [known]
                  WHERE [known].[Id] = [item].[ContainerId]
              );

            IF @@ROWCOUNT = 0
            BEGIN
                BREAK;
            END;
        END;

        INSERT INTO @Steps ([Id])
        SELECT [StepId]
        FROM [Planning].[RoutineItems]
        WHERE [ParentRoutineId] = @Id
          AND [StepId] IS NOT NULL

        UNION

        SELECT [item].[StepId]
        FROM [Planning].[ContainerItems] AS [item]
        INNER JOIN @Containers AS [parent]
            ON [parent].[Id] = [item].[ParentContainerId]
        WHERE [item].[StepId] IS NOT NULL;

        -- Invalidate owners of nested references as well as direct references.
        DECLARE @ReferenceContainers TABLE (Id INT PRIMARY KEY);
        ;WITH Ancestors AS
        (
            SELECT ParentContainerId AS Id FROM [Planning].[ContainerItems] WHERE ReferencedRoutineId=@Id
            UNION ALL
            SELECT [item].ParentContainerId FROM [Planning].[ContainerItems] [item]
            JOIN Ancestors [child] ON [child].Id=[item].ContainerId
        )
        INSERT @ReferenceContainers SELECT DISTINCT Id FROM Ancestors OPTION (MAXRECURSION 32767);
        -- Mark referencing routines as modified before removing their links.
        UPDATE [parent]
        SET [parent].[ModifiedOn] = SYSUTCDATETIME()
        FROM [Planning].[Routines] AS [parent]
        WHERE [parent].[Id] <> @Id
          AND (EXISTS
          (
              SELECT 1
              FROM [Planning].[RoutineItems] AS [reference]
              WHERE [reference].[ParentRoutineId] = [parent].[Id]
                AND [reference].[ReferencedRoutineId] = @Id
          ) OR EXISTS (SELECT 1 FROM [Planning].[RoutineItems] [root]
              JOIN @ReferenceContainers [ancestor] ON [ancestor].Id=[root].ContainerId
              WHERE [root].ParentRoutineId=[parent].Id));

        -- Remove every container-owned row in the deleted tree and every incoming reference.
        DELETE [item]
        FROM [Planning].[ContainerItems] AS [item]
        WHERE [item].[ReferencedRoutineId] = @Id
           OR EXISTS
        (
            SELECT 1
            FROM @Containers AS [owned]
            WHERE [owned].[Id] = [item].[ParentContainerId]
               OR [owned].[Id] = [item].[ContainerId]
        )
           OR EXISTS
        (
            SELECT 1
            FROM @Steps AS [owned]
            WHERE [owned].[Id] = [item].[StepId]
        );

        -- Remove the routine's own rows, incoming references, and any defensive duplicate placements.
        DELETE [item]
        FROM [Planning].[RoutineItems] AS [item]
        WHERE [item].[ParentRoutineId] = @Id
           OR [item].[ReferencedRoutineId] = @Id
           OR EXISTS
        (
            SELECT 1
            FROM @Containers AS [owned]
            WHERE [owned].[Id] = [item].[ContainerId]
        )
           OR EXISTS
        (
            SELECT 1
            FROM @Steps AS [owned]
            WHERE [owned].[Id] = [item].[StepId]
        );

        DELETE FROM [Planning].[GymRoutineItems]
        WHERE [RoutineId] = @Id;

        -- Deleting a routine detaches logs, including locked historical workouts.
        -- Recorded exercises, sets and workout times remain intact.
        UPDATE [Planning].[Workouts] SET [LinkedRoutineId]=NULL,[LinkedRoutineName]=NULL
        WHERE [LinkedRoutineId]=@Id;

        IF EXISTS (SELECT 1 FROM [Planning].[RoutineSchedules] WHERE [RoutineId] = @Id)
            OR EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] WHERE [RoutineId] = @Id)
            UPDATE [Planning].[PlannerSettings] SET [WorkWeekMask] = [WorkWeekMask] WHERE [Id] = 1;
        -- Schedule rules and date exceptions cascade when the routine is deleted.

        DELETE [step]
        FROM [Planning].[Steps] AS [step]
        INNER JOIN @Steps AS [owned]
            ON [owned].[Id] = [step].[Id];

        DELETE [container]
        FROM [Planning].[Containers] AS [container]
        INNER JOIN @Containers AS [owned]
            ON [owned].[Id] = [container].[Id];

        DELETE FROM [Planning].[PlanTimings] WHERE Kind='R' AND Id=@Id;
        DELETE FROM [Planning].[PlanCompletions] WHERE Kind='R' AND Id=@Id;
        DELETE FROM [Planning].[Routines]
        WHERE [Id] = @Id;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;

        THROW;
    END CATCH;
END;

GO
/* Read one coherent snapshot. Expand recurring rules in the business layer only
   for the requested visible range, instead of materialising future dates. */
CREATE OR ALTER PROCEDURE [Planning].[GetScheduleData]
    @Start DATE,
    @End DATE
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @Start IS NULL OR @End IS NULL OR @End < @Start OR DATEDIFF(DAY, @Start, @End) > 73
        THROW 51300, 'Request at most 74 calendar days including overnight carryover.', 1;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        SELECT [s].[BankHolidaysAreDaysOff], [s].[BankHolidayRegion], [s].[WorkWeekMask], [s].[Version],
            (SELECT [LastSuccessUtc] FROM [Planning].[BankHolidaySync] WHERE [Id] = 1) AS [BankHolidaysLastUpdatedUtc],
            (SELECT MAX(YEAR([Date])) FROM [Planning].[BankHolidays] WHERE [Region] = [s].[BankHolidayRegion]) AS [BankHolidayThroughYear]
        FROM [Planning].[PlannerSettings] AS [s] WHERE [s].[Id] = 1;

        SELECT [Date], [ManualHoliday], [WorkdayOverride]
        FROM [Planning].[CalendarDayOverrides] WHERE [Date] BETWEEN @Start AND @End ORDER BY [Date];

        SELECT [b].[Date], [b].[Name]
        FROM [Planning].[BankHolidays] AS [b]
        JOIN [Planning].[PlannerSettings] AS [s] ON [s].[BankHolidayRegion] = [b].[Region]
        WHERE [b].[Date] BETWEEN @Start AND @End ORDER BY [b].[Date];

        SELECT [r].[Id], [r].[Name], [t].[Code] AS [TypeCode], [r].[CreatedOn], [r].[ModifiedOn],
            [rs].[DayKind], [rs].[WeekdayMask], [rs].[WeekdayMode],
            (SELECT COUNT(*) FROM [Planning].[RoutineDateOverrides] AS [d] WHERE [d].[RoutineId] = [r].[Id] AND [d].[IsIncluded] = 1) AS [ManualDateCount]
        FROM [Planning].[Routines] AS [r]
        JOIN [Planning].[RoutineTypes] AS [t] ON [t].[Id] = [r].[TypeId]
        LEFT JOIN [Planning].[RoutineSchedules] AS [rs] ON [rs].[RoutineId] = [r].[Id]
        WHERE [rs].[RoutineId] IS NOT NULL OR EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] AS [d] WHERE [d].[RoutineId] = [r].[Id])
        ORDER BY [r].[Name], [r].[Id];

        SELECT [RoutineId], [Date], [IsIncluded] FROM [Planning].[RoutineDateOverrides]
        WHERE [Date] BETWEEN @Start AND @End ORDER BY [Date], [RoutineId];
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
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

GO
CREATE OR ALTER PROCEDURE [Planning].[SearchCardio] @Activity NVARCHAR(75)=NULL,@Page INT=NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Page<1 THROW 51500,'Choose a valid page.',1;
    DECLARE @Count INT=(SELECT COUNT(*) FROM [Planning].[CardioSessions] WHERE @Activity IS NULL OR Activity=@Activity);
    DECLARE @Pages INT=CASE WHEN @Count=0 THEN 1 ELSE CEILING(@Count/15.0) END;
    SET @Page=CASE WHEN @Page IS NULL THEN 1 WHEN @Page>@Pages THEN @Pages ELSE @Page END;
    SELECT @Count AS TotalCount,@Page AS PageNumber,@Pages AS TotalPages;
    SELECT DISTINCT Activity FROM [Planning].[CardioSessions] ORDER BY Activity;
    SELECT *,DATEADD(DAY,1,CreatedOnUtc) AS LocksAtUtc,SYSUTCDATETIME() AS ServerNowUtc FROM [Planning].[CardioSessions]
    WHERE @Activity IS NULL OR Activity=@Activity ORDER BY CreatedOnUtc DESC,Id DESC OFFSET (@Page-1)*15 ROWS FETCH NEXT 15 ROWS ONLY;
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

GO
