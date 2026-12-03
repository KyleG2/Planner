/* Disposable database only. All successful fixtures roll back. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE N'%Tests' THROW 51699,'Use a disposable database whose name ends in Tests.',1;
BEGIN TRANSACTION;
DECLARE @TypeId INT=(SELECT Id FROM Planning.RoutineTypes WHERE Code='Regular'),@Target INT,@Owner INT,@Kept INT,@Direct INT;
INSERT Planning.Routines(Name,TypeId) VALUES(N'Delete validation target',@TypeId);SET @Target=SCOPE_IDENTITY();
INSERT Planning.Routines(Name,TypeId) VALUES(N'Delete validation owner',@TypeId);SET @Owner=SCOPE_IDENTITY();
INSERT Planning.Routines(Name,TypeId) VALUES(N'Delete validation kept',@TypeId);SET @Kept=SCOPE_IDENTITY();
INSERT Planning.Routines(Name,TypeId) VALUES(N'Delete validation direct',@TypeId);SET @Direct=SCOPE_IDENTITY();
DECLARE @Root INT,@Nested INT,@Owned INT,@OwnedNested INT,@Step INT;
INSERT Planning.Containers(Name) VALUES(N'Referencing root');SET @Root=SCOPE_IDENTITY();
INSERT Planning.Containers(Name) VALUES(N'Referencing nested');SET @Nested=SCOPE_IDENTITY();
INSERT Planning.Containers(Name) VALUES(N'Owned root');SET @Owned=SCOPE_IDENTITY();
INSERT Planning.Containers(Name) VALUES(N'Owned nested');SET @OwnedNested=SCOPE_IDENTITY();
INSERT Planning.Steps([Text]) VALUES(N'Owned step');SET @Step=SCOPE_IDENTITY();
INSERT Planning.RoutineItems(ParentRoutineId,ContainerId,Position) VALUES(@Owner,@Root,1),(@Target,@Owned,1);
INSERT Planning.RoutineItems(ParentRoutineId,ReferencedRoutineId,Position) VALUES(@Direct,@Target,1);
INSERT Planning.ContainerItems(ParentContainerId,ContainerId,Position) VALUES(@Root,@Nested,1),(@Owned,@OwnedNested,1);
INSERT Planning.ContainerItems(ParentContainerId,ReferencedRoutineId,Position) VALUES(@Nested,@Target,1),(@Owned,@Kept,2);
INSERT Planning.ContainerItems(ParentContainerId,StepId,Position) VALUES(@OwnedNested,@Step,1);
INSERT Planning.RoutineSchedules(RoutineId,WeekdayMask) VALUES(@Target,127);
INSERT Planning.RoutineDateOverrides VALUES(@Target,'20260917',1);
DECLARE @TargetVersion BINARY(8)=(SELECT Version FROM Planning.Routines WHERE Id=@Target),
    @OwnerVersion BINARY(8)=(SELECT Version FROM Planning.Routines WHERE Id=@Owner),
    @DirectVersion BINARY(8)=(SELECT Version FROM Planning.Routines WHERE Id=@Direct),
    @Calendar BINARY(8)=(SELECT Version FROM Planning.PlannerSettings WHERE Id=1),@Order Planning.ItemPositionList;
EXEC Planning.ApplyRoutineEdit @RoutineId=@Target,@Action=N'DeleteRoutine',@ExpectedVersion=@TargetVersion,@Order=@Order;
IF EXISTS(SELECT 1 FROM Planning.Routines WHERE Id=@Target) OR EXISTS(SELECT 1 FROM Planning.RoutineItems WHERE ReferencedRoutineId=@Target)
    OR EXISTS(SELECT 1 FROM Planning.ContainerItems WHERE ReferencedRoutineId=@Target) THROW 51699,'Routine or incoming references survived deletion.',1;
IF EXISTS(SELECT 1 FROM Planning.Containers WHERE Id IN (@Owned,@OwnedNested)) OR EXISTS(SELECT 1 FROM Planning.Steps WHERE Id=@Step)
    THROW 51699,'Owned subtree survived deletion.',1;
IF NOT EXISTS(SELECT 1 FROM Planning.Routines WHERE Id=@Kept) OR (SELECT COUNT(*) FROM Planning.Containers WHERE Id IN (@Root,@Nested))<>2
    THROW 51699,'Deletion removed referenced or referencing content.',1;
IF @OwnerVersion=(SELECT Version FROM Planning.Routines WHERE Id=@Owner) OR @Calendar=(SELECT Version FROM Planning.PlannerSettings WHERE Id=1)
    OR @DirectVersion=(SELECT Version FROM Planning.Routines WHERE Id=@Direct)
    THROW 51699,'Referencing editor or calendar was not invalidated.',1;
IF EXISTS(SELECT 1 FROM Planning.RoutineSchedules WHERE RoutineId=@Target) OR EXISTS(SELECT 1 FROM Planning.RoutineDateOverrides WHERE RoutineId=@Target)
    THROW 51699,'Schedule references survived deletion.',1;
ROLLBACK TRANSACTION;

BEGIN TRANSACTION;
DECLARE @Entry INT,@Token UNIQUEIDENTIFIER=NEWID(),@Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'),@One UNIQUEIDENTIFIER=NEWID(),@Two UNIQUEIDENTIFIER=NEWID();
SET @Calendar=(SELECT Version FROM Planning.PlannerSettings WHERE Id=1);
DECLARE @Definition NVARCHAR(MAX)=(SELECT 'R' AS [type],'Pruning validation' AS title,CAST(1 AS BIT) AS isRecurring,CAST(1 AS BIT) AS isScheduled,127 AS weekdayMask,CAST(1 AS BIT) AS sameTimeEveryDay,
    JSON_QUERY((SELECT id,[text] FROM (VALUES(@One,'First'),(@Two,'Second')) AS i(id,[text]) FOR JSON PATH)) AS items,JSON_QUERY('[]') AS times FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
EXEC Planning.SavePlannerEntry @Id=@Entry OUTPUT,@CreationToken=@Token,@CalendarVersion=@Calendar,@Definition=@Definition;
UPDATE Planning.PlannerEntries SET CreatedDate=DATEADD(DAY,-1,@Today) WHERE Id=@Entry;
INSERT Planning.PlannerEntryProgress VALUES(@Entry,DATEADD(DAY,-1,@Today),@One),(@Entry,@Today,@Two),(@Entry,DATEADD(DAY,1,@Today),@One);
DECLARE @Result TABLE(Payload NVARCHAR(MAX));
INSERT @Result EXEC Planning.GetPlannerData @Entry;
IF EXISTS(SELECT 1 FROM Planning.PlannerEntryProgress WHERE EntryId=@Entry AND [Date]<@Today) THROW 51699,'Old progress was retained.',1;
IF (SELECT COUNT(*) FROM Planning.PlannerEntryProgress WHERE EntryId=@Entry)<>2 THROW 51699,'Current or future progress was removed.',1;
IF JSON_VALUE((SELECT Payload FROM @Result),'$.Entries[0].Title')<>N'Pruning validation' THROW 51699,'JSON snapshot is incomplete.',1;
IF DATABASE_PRINCIPAL_ID(N'EntryTestApplication') IS NULL
BEGIN
    CREATE USER EntryTestApplication WITHOUT LOGIN;
    ALTER ROLE PlannerApplication ADD MEMBER EntryTestApplication;
END;
EXECUTE AS USER=N'EntryTestApplication';
DELETE FROM @Result;
INSERT @Result EXEC Planning.GetPlannerData @Entry;
REVERT;
ROLLBACK TRANSACTION;
PRINT 'Planning SQL checks passed: deletion, nested ownership, schedule invalidation, sparse progress and application permissions.';
