/* Disposable database only. Retains the expired fixture for HTTP/browser tests. */
SET NOCOUNT ON;
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE N'%Tests' THROW 51599, 'Use a disposable database whose name ends in Tests.', 1;
DECLARE @Exercise INT, @Routine INT, @Workout INT, @Capped BIT, @Token UNIQUEIDENTIFIER=NEWID(), @Today DATE=CONVERT(DATE,SYSUTCDATETIME()), @Started DATETIME2(3)=SYSUTCDATETIME();
EXEC Planning.CreateExercise @Name=N'Lock and permissions test exercise',@Id=@Exercise OUTPUT;
INSERT Planning.Routines (Name,TypeId) SELECT N'Historical workout link test',Id FROM Planning.RoutineTypes WHERE Code=N'Gym';
SET @Routine=CONVERT(INT,SCOPE_IDENTITY());
EXEC Planning.CreateWorkout @CreationToken=@Token,@TimeZoneId=N'Etc/UTC',@LocalDate=@Today,@Id=@Workout OUTPUT,@TemplateCapped=@Capped OUTPUT;
DECLARE @Items Planning.WorkoutItemList,@Sets Planning.WorkoutSetList,@One UNIQUEIDENTIFIER=NEWID(),@Two UNIQUEIDENTIFIER=NEWID(),@Version BINARY(8);
INSERT @Items VALUES(@One,@Exercise,1,5,1,90),(@Two,@Exercise,2,1,0,0);
INSERT @Sets VALUES(@One,1,8,30),(@One,2,NULL,25),(@One,3,6,20),(@One,4,0,15),(@One,5,0,10),(@Two,1,0,0);
SELECT @Version=Version FROM Planning.Workouts WHERE Id=@Workout;
EXEC Planning.SaveWorkout @Workout,@Version,N'Expired workout validation',@Routine,@Started,NULL,0,@Items,@Sets;
IF (SELECT COUNT(*) FROM Planning.WorkoutItems WHERE WorkoutId=@Workout)<>2 THROW 51599,'Draft sets removed before finishing.',1;
UPDATE Planning.Workouts SET CreatedOnUtc=DATEADD(HOUR,-24,SYSUTCDATETIME()),LocalDate=DATEADD(DAY,-1,@Today) WHERE Id=@Workout;
SELECT @Version=Version FROM Planning.Workouts WHERE Id=@Workout;
BEGIN TRY
    EXEC Planning.SaveWorkout @Workout,@Version,N'Must not save',@Routine,@Started,NULL,0,@Items,@Sets;
    THROW 51599,'Save accepted at the 24-hour boundary.',1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER()<>51502 THROW;
END CATCH;
IF @Version<>(SELECT Version FROM Planning.Workouts WHERE Id=@Workout) THROW 51599,'Rejected expired save altered the workout.',1;
EXEC Planning.GetWorkout @Workout;
IF (SELECT COUNT(*) FROM Planning.WorkoutItems WHERE WorkoutId=@Workout)<>1 OR (SELECT COUNT(*) FROM Planning.WorkoutSets WHERE WorkoutId=@Workout)<>3
    THROW 51599,'Expired draft normalization failed.',1;
IF NOT EXISTS(SELECT 1 FROM Planning.WorkoutSets WHERE WorkoutId=@Workout AND SetNumber=2 AND Reps=0) THROW 51599,'Interior zero lost.',1;
SELECT @Version=Version FROM Planning.Workouts WHERE Id=@Workout;
EXEC Planning.GetWorkout @Workout;
IF @Version<>(SELECT Version FROM Planning.Workouts WHERE Id=@Workout) THROW 51599,'Reading history mutated a locked workout.',1;
EXEC Planning.DeleteRoutine @Routine;
IF NOT EXISTS(SELECT 1 FROM Planning.Workouts WHERE Id=@Workout AND LinkedRoutineId IS NULL AND LinkedRoutineName IS NULL)
    OR (SELECT COUNT(*) FROM Planning.WorkoutSets WHERE WorkoutId=@Workout)<>3
    THROW 51599,'Deleting a routine did not detach the preserved workout.',1;
IF DATABASE_PRINCIPAL_ID(N'WorkoutTestApplication') IS NULL
BEGIN
    CREATE USER WorkoutTestApplication WITHOUT LOGIN;
    ALTER ROLE PlannerApplication ADD MEMBER WorkoutTestApplication;
END;
-- Recompile under the actual application role so TVP permissions are checked.
EXECUTE AS USER=N'WorkoutTestApplication';
EXEC(N'DECLARE @Items Planning.WorkoutItemList, @Sets Planning.WorkoutSetList, @Ids Planning.IdList;
    EXEC Planning.GetWorkoutOptions;
    DECLARE @Exercise INT; EXEC Planning.CreateExercise N''Application catalogue test'',@Exercise OUTPUT;
    INSERT @Ids VALUES(@Exercise); EXEC Planning.GetWorkoutHistory @Ids;');
BEGIN TRY
    EXEC(N'UPDATE Planning.Workouts SET Title=N''Forbidden direct update'';');
    THROW 51599,'Application role can write tables directly.',1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER()<>229 THROW;
END CATCH;
REVERT;
SELECT N'Workout SQL checks passed' AS Result,@Workout AS ExpiredWorkoutId,@Routine AS DeletedRoutineId;
