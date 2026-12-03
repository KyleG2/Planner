SET NOCOUNT ON; SET XACT_ABORT ON; SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON;
IF DB_NAME() NOT LIKE N'%Tests' THROW 51699,'Use a disposable database ending in Tests.',1;
BEGIN TRANSACTION;
DECLARE @Id INT;
INSERT Planning.PlannerEntries(CreationToken,[Type],Title,CreatedDate,IsRecurring,IsScheduled,IntervalEvery,IntervalUnit,IntervalStartDate)
VALUES(NEWID(),'T','Interval SQL test','20240101',1,1,1,'M','20260131');
SET @Id=SCOPE_IDENTITY();
IF PlanningInternal.EntryOccursOn(@Id,'20260228')<>1 OR PlanningInternal.EntryOccursOn(@Id,'20260331')<>1 OR PlanningInternal.EntryOccursOn(@Id,'20260328')<>0
    THROW 51699,'Monthly anchor changed.',1;
UPDATE Planning.PlannerEntries SET IntervalUnit='Y',IntervalStartDate='20240229' WHERE Id=@Id;
IF PlanningInternal.EntryOccursOn(@Id,'20250228')<>1 OR PlanningInternal.EntryOccursOn(@Id,'20280329')<>0 OR PlanningInternal.EntryOccursOn(@Id,'20280229')<>1
    THROW 51699,'Leap-day recurrence failed.',1;
DECLARE @Workout INT,@Exercise INT,@Item UNIQUEIDENTIFIER=NEWID(),@Version BINARY(8);
INSERT Planning.Exercises(Name) VALUES('Deletion fixture '+CONVERT(VARCHAR(36),NEWID()));SET @Exercise=SCOPE_IDENTITY();
INSERT Planning.Workouts(CreationToken,Title,CreatedOnUtc,TimeZoneId,LocalDate,StartedAtUtc)
VALUES(NEWID(),'Expired deletion test',DATEADD(DAY,-2,SYSUTCDATETIME()),'Europe/London',DATEADD(DAY,-2,GETDATE()),DATEADD(DAY,-2,SYSUTCDATETIME()));
SET @Workout=SCOPE_IDENTITY();
INSERT Planning.WorkoutItems(WorkoutId,Id,ExerciseId,Position,SetCount,AllowDropsets) VALUES(@Workout,@Item,@Exercise,1,1,0);
INSERT Planning.WorkoutSets(WorkoutId,ItemId,SetNumber,Reps,Weight) VALUES(@Workout,@Item,1,8,20);
SELECT @Version=Version FROM Planning.Workouts WHERE Id=@Workout;
EXEC Planning.DeleteWorkout @Id=@Workout,@ExpectedVersion=@Version;
IF EXISTS(SELECT 1 FROM Planning.Workouts WHERE Id=@Workout) OR EXISTS(SELECT 1 FROM Planning.WorkoutItems WHERE WorkoutId=@Workout) OR EXISTS(SELECT 1 FROM Planning.WorkoutSets WHERE WorkoutId=@Workout)
    THROW 51699,'Workout deletion did not cascade.',1;
IF NOT EXISTS(SELECT 1 FROM Planning.Exercises WHERE Id=@Exercise) THROW 51699,'Workout deletion removed catalogue exercise.',1;
DECLARE @Routine INT,@CalendarVersion BINARY(8),@Dates Planning.CalendarDateChanges,@Yesterday DATE=DATEADD(DAY,-1,CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time'));
INSERT Planning.Routines(Name,TypeId) SELECT 'Past occurrence hide fixture',Id FROM Planning.RoutineTypes WHERE Code='Regular';
SET @Routine=SCOPE_IDENTITY();
INSERT Planning.RoutineSchedules(RoutineId,WeekdayMask) VALUES(@Routine,127);
SELECT @CalendarVersion=Version FROM Planning.PlannerSettings WHERE Id=1;
INSERT @Dates VALUES(@Yesterday,0);
EXEC Planning.ApplyScheduleEdit @Action='RoutineDates',@ExpectedVersion=@CalendarVersion,@Dates=@Dates,@RoutineId=@Routine;
IF NOT EXISTS(SELECT 1 FROM Planning.RoutineDateOverrides WHERE RoutineId=@Routine AND [Date]=@Yesterday AND IsIncluded=0)
    THROW 51699,'Past routine occurrence could not be hidden.',1;
ROLLBACK;
PRINT 'SQL refinement checks passed: month/year anchors, expired workout deletion with catalogue preservation, and hiding past routine dates.';
