-- Idempotency uses the full planned occurrence/placement identity, never routine + date.
CREATE PROCEDURE [Planning].[OpenPlanWorkout]@RoutineId INT,@Date DATE,@SessionKey NVARCHAR(1000)
AS
BEGIN
 SET NOCOUNT ON;SET XACT_ABORT ON;
 BEGIN TRY
 BEGIN TRANSACTION;EXEC [PlanningInternal].[AcquireGraphMutationLock];
 DECLARE @Hash BINARY(32)=HASHBYTES('SHA2_256',@SessionKey),@Id INT,@Capped BIT,
 @Today DATE=CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time');
 IF NULLIF(@SessionKey,N'') IS NULL THROW 51500,'A planned session identity is required.',1;
 SELECT @Id=s.WorkoutId FROM [Planning].[PlannedWorkoutSessions]s JOIN [Planning].[Workouts]w ON w.Id=s.WorkoutId
 WHERE s.SessionHash=@Hash AND s.SessionKey=@SessionKey;
 IF @Id IS NULL
 BEGIN
  IF @Date<>@Today THROW 51500,'New workout logs can only be created for today. No log was captured for this planned session.',1;
  IF NOT EXISTS(SELECT 1 FROM [Planning].[Routines]r JOIN [Planning].[RoutineTypes]t ON t.Id=r.TypeId WHERE r.Id=@RoutineId AND t.Code='Gym')THROW 51500,'This gym routine is unavailable; an existing captured log can still be opened.',1;
  DECLARE @Token UNIQUEIDENTIFIER=NEWID();
  EXEC [Planning].[CreateWorkout]@CreationToken=@Token,@TimeZoneId=N'Europe/London',@LocalDate=@Date,@SourceRoutineId=@RoutineId,@Id=@Id OUTPUT,@TemplateCapped=@Capped OUTPUT;
  DELETE [Planning].[PlannedWorkoutSessions]WHERE SessionHash=@Hash;
  INSERT [Planning].[PlannedWorkoutSessions](SessionHash,SessionKey,[Date],RoutineId,WorkoutId)VALUES(@Hash,@SessionKey,@Date,@RoutineId,@Id);
 END;
 SELECT @Id;COMMIT;
 END TRY
 BEGIN CATCH IF XACT_STATE()<>0 ROLLBACK;THROW;END CATCH;
END;
