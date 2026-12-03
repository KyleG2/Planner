-- Imports the bounded, server-authored DemoSamplePlanner manifest inside StartDemo's transaction.
-- Temporary keys resolve to newly owned IDs; browsers cannot supply a seed document or owner.
CREATE PROCEDURE [PlanningInternal].[SeedDemoOwner] @Today DATE,@TimeZoneId NVARCHAR(100),@SampleJson NVARCHAR(MAX)
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 OR ISJSON(@SampleJson,OBJECT)<>1 OR DATALENGTH(@SampleJson)>250000
        THROW 51000,'A bounded demo seed transaction is required.',1;
    DECLARE @Created DATETIME2(3)=CONVERT(DATETIMEOFFSET(3),JSON_VALUE(@SampleJson,'$.createdAtUtc'));
    INSERT [Planning].[PlannerSettings](Id,BankHolidayRegion,WorkWeekMask) VALUES(1,N'scotland',31);
    DECLARE @Routines TABLE([Key] NVARCHAR(30) PRIMARY KEY,Id INT NULL,Document NVARCHAR(MAX));
    DECLARE @Entries TABLE([Key] NVARCHAR(30) PRIMARY KEY,Id INT NULL,Document NVARCHAR(MAX));
    INSERT @Routines([Key],Document) SELECT JSON_VALUE(value,'$.key'),value FROM OPENJSON(@SampleJson,'$.routines');
    INSERT @Entries([Key],Document) SELECT JSON_VALUE(value,'$.key'),value FROM OPENJSON(@SampleJson,'$.entries');
    IF (SELECT COUNT(*) FROM @Routines) NOT BETWEEN 1 AND 10 OR (SELECT COUNT(*) FROM @Entries) NOT BETWEEN 1 AND 20
        THROW 51000,'Invalid demo content size.',1;
    DECLARE @Key NVARCHAR(30),@Doc NVARCHAR(MAX),@Id INT,@Type INT,@Mask TINYINT,@Start INT;
    WHILE EXISTS(SELECT 1 FROM @Routines WHERE Id IS NULL)
    BEGIN
        SELECT TOP(1) @Key=[Key],@Doc=Document FROM @Routines WHERE Id IS NULL ORDER BY [Key];
        SET @Type=NULL; SELECT @Type=Id FROM [Planning].[RoutineTypes] WHERE Code=JSON_VALUE(@Doc,'$.type');
        INSERT [Planning].[Routines](Name,TypeId,CreatedOn,RuleFrom)
            VALUES(JSON_VALUE(@Doc,'$.name'),@Type,@Created,CONVERT(DATE,@Created));
        SET @Id=CONVERT(INT,SCOPE_IDENTITY()); UPDATE @Routines SET Id=@Id WHERE [Key]=@Key;
    END;
    INSERT [Planning].[Exercises](Name)
        SELECT DISTINCT x.Name FROM @Routines r CROSS APPLY OPENJSON(r.Document,'$.exercises') WITH(Name NVARCHAR(75) '$.name') x;
    DECLARE @Positions TABLE(Position INT PRIMARY KEY,Document NVARCHAR(MAX));
    DECLARE @Position INT,@Node NVARCHAR(MAX),@Step INT,@Reference INT;
    -- Resolve links after creating every routine, independently of document order.
    DECLARE routine_cursor CURSOR LOCAL FAST_FORWARD FOR SELECT [Key],Id,Document FROM @Routines;
    OPEN routine_cursor; FETCH NEXT FROM routine_cursor INTO @Key,@Id,@Doc;
    WHILE @@FETCH_STATUS=0
    BEGIN
        SET @Mask=TRY_CONVERT(TINYINT,JSON_VALUE(@Doc,'$.weekdayMask'));
        SET @Start=TRY_CONVERT(INT,JSON_VALUE(@Doc,'$.startMinutes'));
        IF @Mask IS NOT NULL INSERT [Planning].[RoutineSchedules](RoutineId,WeekdayMask) VALUES(@Id,@Mask);
        IF @Start IS NOT NULL INSERT [Planning].[PlanTimings](Kind,Id,Times) VALUES('R',@Id,JSON_OBJECT('root':@Start));
        IF JSON_VALUE(@Doc,'$.includeToday')='true'
            INSERT [Planning].[RoutineDateOverrides](RoutineId,[Date],IsIncluded) VALUES(@Id,@Today,1);
        DELETE @Positions;
        INSERT @Positions SELECT CONVERT(INT,[key])+1,value FROM OPENJSON(@Doc,'$.steps');
        WHILE EXISTS(SELECT 1 FROM @Positions)
        BEGIN
            SELECT TOP(1) @Position=Position,@Node=Document FROM @Positions ORDER BY Position;
            SET @Step=NULL; SET @Reference=NULL;
            IF JSON_VALUE(@Node,'$.referenceKey') IS NOT NULL
            BEGIN
                SELECT @Reference=Id FROM @Routines WHERE [Key]=JSON_VALUE(@Node,'$.referenceKey');
                IF @Reference IS NULL THROW 51000,'Invalid demo routine reference.',1;
            END
            ELSE
            BEGIN
                INSERT [Planning].[Steps]([Text]) VALUES(JSON_VALUE(@Node,'$.text'));
                SET @Step=CONVERT(INT,SCOPE_IDENTITY());
            END;
            INSERT [Planning].[RoutineItems](ParentRoutineId,StepId,ReferencedRoutineId,Position) VALUES(@Id,@Step,@Reference,@Position);
            DELETE @Positions WHERE Position=@Position;
        END;
        INSERT [Planning].[GymRoutineItems](RoutineId,ExerciseId,Weight,Sets,RestAfterSets,Position)
            SELECT @Id,e.Id,x.Weight,x.Sets,x.RestSeconds,CONVERT(INT,j.[key])+1
            FROM OPENJSON(@Doc,'$.exercises') j CROSS APPLY OPENJSON(j.value)
                WITH(Name NVARCHAR(75) '$.name',Weight DECIMAL(8,2) '$.weight',Sets INT '$.sets',RestSeconds INT '$.restSeconds') x
            JOIN [Planning].[Exercises] e ON e.Name=x.Name;
        FETCH NEXT FROM routine_cursor INTO @Key,@Id,@Doc;
    END;
    CLOSE routine_cursor; DEALLOCATE routine_cursor;

    WHILE EXISTS(SELECT 1 FROM @Entries WHERE Id IS NULL)
    BEGIN
        SELECT TOP(1) @Key=[Key],@Doc=Document FROM @Entries WHERE Id IS NULL ORDER BY [Key];
        INSERT [Planning].[PlannerEntries](CreationToken,[Type],Title,CreatedDate,[Date],[Time],EndTime,IsRecurring,IsScheduled,WeekdayMask,Location,CreatedOnUtc)
            SELECT NEWID(),x.[Type],x.Title,x.CreatedDate,x.[Date],x.[Time],x.EndTime,x.IsRecurring,x.IsScheduled,x.WeekdayMask,x.Location,@Created
            FROM OPENJSON(@Doc) WITH([Type] CHAR(1) '$.type',Title NVARCHAR(150) '$.title',CreatedDate DATE '$.createdDate',
                [Date] DATE '$.date',[Time] TIME(0) '$.time',EndTime TIME(0) '$.endTime',IsRecurring BIT '$.isRecurring',
                IsScheduled BIT '$.isScheduled',WeekdayMask TINYINT '$.weekdayMask',Location NVARCHAR(250) '$.location') x;
        SET @Id=CONVERT(INT,SCOPE_IDENTITY()); UPDATE @Entries SET Id=@Id WHERE [Key]=@Key;
        INSERT [Planning].[PlannerEntryItems](EntryId,Id,[Text],Position,IsChecked,CompletedAtUtc)
            SELECT @Id,NEWID(),x.[Text],CONVERT(INT,j.[key])+1,x.IsChecked,CASE WHEN x.IsChecked=1 THEN SYSUTCDATETIME() ELSE NULL END
            FROM OPENJSON(@Doc,'$.items') j CROSS APPLY OPENJSON(j.value) WITH([Text] NVARCHAR(300) '$.text',IsChecked BIT '$.isChecked') x;
    END;
    INSERT [Planning].[EntryOutcomes](EntryId,[Date],IsFulfilled)
        SELECT e.Id,x.[Date],x.IsFulfilled FROM OPENJSON(@SampleJson,'$.outcomes')
            WITH(EntryKey NVARCHAR(30) '$.entryKey',[Date] DATE '$.date',IsFulfilled BIT '$.isFulfilled') x JOIN @Entries e ON e.[Key]=x.EntryKey;

    DECLARE @Workouts TABLE(Position INT PRIMARY KEY,Document NVARCHAR(MAX));
    INSERT @Workouts SELECT CONVERT(INT,[key]),value FROM OPENJSON(@SampleJson,'$.workouts');
    DECLARE @Workout INT,@Exercise INT,@Item UNIQUEIDENTIFIER,@RoutineName NVARCHAR(150);
    WHILE EXISTS(SELECT 1 FROM @Workouts)
    BEGIN
        SELECT TOP(1) @Position=Position,@Doc=Document FROM @Workouts ORDER BY Position;
        SET @Reference=NULL; SET @RoutineName=NULL;
        SELECT @Reference=Id,@RoutineName=JSON_VALUE(Document,'$.name') FROM @Routines WHERE [Key]=JSON_VALUE(@Doc,'$.routineKey');
        IF @Reference IS NULL THROW 51000,'Invalid demo workout reference.',1;
        INSERT [Planning].[Workouts](CreationToken,Title,TimeZoneId,LocalDate,StartedAtUtc,FinishedAtUtc,CompletedAtUtc,LinkedRoutineId,LinkedRoutineName,IsFinalized,CreatedOnUtc)
            SELECT NEWID(),x.Title,@TimeZoneId,x.LocalDate,CONVERT(DATETIME2(3),x.StartedAtUtc),CONVERT(DATETIME2(3),x.FinishedAtUtc),
                CONVERT(DATETIME2(3),x.FinishedAtUtc),@Reference,@RoutineName,1,CONVERT(DATETIME2(3),x.StartedAtUtc)
            FROM OPENJSON(@Doc) WITH(Title NVARCHAR(150) '$.title',LocalDate DATE '$.localDate',StartedAtUtc DATETIMEOFFSET(3) '$.startedAtUtc',FinishedAtUtc DATETIMEOFFSET(3) '$.finishedAtUtc') x;
        SET @Workout=CONVERT(INT,SCOPE_IDENTITY());
        DELETE @Positions;
        INSERT @Positions SELECT CONVERT(INT,[key])+1,value FROM OPENJSON(@Doc,'$.items');
        WHILE EXISTS(SELECT 1 FROM @Positions)
        BEGIN
            SELECT TOP(1) @Start=Position,@Node=Document FROM @Positions ORDER BY Position;
            SET @Item=NEWID(); SET @Exercise=NULL;
            SELECT @Exercise=Id FROM [Planning].[Exercises] WHERE Name=JSON_VALUE(@Node,'$.name');
            INSERT [Planning].[WorkoutItems](WorkoutId,Id,ExerciseId,Position,SetCount,AllowDropsets,RestSeconds)
                VALUES(@Workout,@Item,@Exercise,@Start,(SELECT COUNT(*) FROM OPENJSON(@Node,'$.sets')),0,CONVERT(INT,JSON_VALUE(@Node,'$.restSeconds')));
            INSERT [Planning].[WorkoutSets](WorkoutId,ItemId,SetNumber,Reps,Weight)
                SELECT @Workout,@Item,SetNumber,Reps,Weight FROM OPENJSON(@Node,'$.sets') WITH(SetNumber TINYINT '$.setNumber',Reps INT '$.reps',Weight DECIMAL(8,2) '$.weight');
            DELETE @Positions WHERE Position=@Start;
        END;
        DELETE @Workouts WHERE Position=@Position;
    END;
    INSERT [Planning].[CardioSessions](CreationToken,Activity,Title,TimeZoneId,LocalDate,StartedAtUtc,DurationSeconds,DistanceKm,Notes,CreatedOnUtc)
        SELECT NEWID(),x.Activity,x.Title,@TimeZoneId,x.LocalDate,CONVERT(DATETIME2(3),x.StartedAtUtc),x.DurationSeconds,x.DistanceKm,x.Notes,CONVERT(DATETIME2(3),x.StartedAtUtc)
        FROM OPENJSON(@SampleJson,'$.cardio') WITH(Activity NVARCHAR(75) '$.activity',Title NVARCHAR(150) '$.title',LocalDate DATE '$.localDate',
            StartedAtUtc DATETIMEOFFSET(3) '$.startedAtUtc',DurationSeconds INT '$.durationSeconds',DistanceKm DECIMAL(9,3) '$.distanceKm',Notes NVARCHAR(500) '$.notes') x;

    DECLARE @Books TABLE(Position INT PRIMARY KEY,Document NVARCHAR(MAX));
    DECLARE @Dependencies TABLE(Position INT IDENTITY PRIMARY KEY,Path NVARCHAR(100),EntryKey NVARCHAR(30));
    DECLARE @Book UNIQUEIDENTIFIER,@Definitions NVARCHAR(MAX),@Path NVARCHAR(100);
    INSERT @Books SELECT CONVERT(INT,[key]),value FROM OPENJSON(@SampleJson,'$.habitBooks');
    WHILE EXISTS(SELECT 1 FROM @Books)
    BEGIN
        SELECT TOP(1) @Position=Position,@Doc=Document FROM @Books ORDER BY Position;
        SET @Book=CONVERT(UNIQUEIDENTIFIER,JSON_VALUE(@Doc,'$.id')); SET @Definitions=JSON_QUERY(@Doc,'$.definitions');
        DELETE @Dependencies;
        INSERT @Dependencies(Path,EntryKey)
            SELECT N'$['+h.[key]+N'].dependencies['+d.[key]+N']',JSON_VALUE(d.value,'$.entryKey')
            FROM OPENJSON(@Definitions) h CROSS APPLY OPENJSON(h.value,'$.dependencies') d WHERE JSON_VALUE(d.value,'$.entryKey') IS NOT NULL;
        WHILE EXISTS(SELECT 1 FROM @Dependencies)
        BEGIN
            SELECT TOP(1) @Start=Position,@Path=Path,@Key=EntryKey FROM @Dependencies ORDER BY Position;
            SET @Id=NULL; SELECT @Id=Id FROM @Entries WHERE [Key]=@Key;
            IF @Id IS NULL THROW 51000,'Invalid demo habit reference.',1;
            SET @Definitions=JSON_MODIFY(JSON_MODIFY(@Definitions,@Path+N'.entryId',@Id),@Path+N'.entryKey',NULL);
            DELETE @Dependencies WHERE Position=@Start;
        END;
        INSERT [Planning].[HabitBooks](Id,[Month],Title,TimeZoneId,Definitions)
            VALUES(@Book,CONVERT(DATE,JSON_VALUE(@Doc,'$.month')),JSON_VALUE(@Doc,'$.title'),@TimeZoneId,@Definitions);
        INSERT [Planning].[HabitRecords](BookId,HabitId,[Date],[Value])
            SELECT @Book,HabitId,[Date],[Value] FROM OPENJSON(@Doc,'$.records') WITH(HabitId UNIQUEIDENTIFIER '$.habitId',[Date] DATE '$.date',[Value] NVARCHAR(16) '$.value');
        DELETE @Books WHERE Position=@Position;
    END;
END;

