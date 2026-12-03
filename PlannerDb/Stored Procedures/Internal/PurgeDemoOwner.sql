-- Transaction-owned removal of one authoritative demo owner. Called by restart and cleanup;
-- real owners never qualify. The caller's transaction makes content/metadata removal atomic.
CREATE PROCEDURE [PlanningInternal].[PurgeDemoOwner] @Id UNIQUEIDENTIFIER
AS
BEGIN
    SET NOCOUNT ON;
    IF @@TRANCOUNT=0 OR (DB_NAME() NOT LIKE N'%[_]Demo' AND DB_NAME() NOT LIKE N'%[_]DemoTest')
        THROW 51000,'A dedicated demo cleanup transaction is required.',1;
    DECLARE @Now DATETIME2(3)=SYSUTCDATETIME(),@Owner UNIQUEIDENTIFIER;
    DECLARE @Prior UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
        @PriorCleanup BIT=TRY_CONVERT(BIT,SESSION_CONTEXT(N'PlannerDemoCleanup'));
    SELECT @Owner=OwnerId FROM [PlanningInternal].[DemoSessions] WITH(UPDLOCK)
        WHERE Id=@Id AND (State='Ended' OR (State='Active' AND (ExpiresAtUtc<=@Now OR DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)<=@Now)));
    IF @Owner IS NULL RETURN;
    EXEC [PlanningInternal].[AcquireGraphMutationLock];
    BEGIN TRY
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Owner,@Cleanup=1;
        DELETE [Planning].[WorkoutSets] WHERE OwnerId=@Owner;
        DELETE [Planning].[WorkoutItems] WHERE OwnerId=@Owner;
        DELETE [Planning].[Workouts] WHERE OwnerId=@Owner;
        DELETE [Planning].[GymRoutineItems] WHERE OwnerId=@Owner;
        DELETE [Planning].[RoutineItems] WHERE OwnerId=@Owner;
        DELETE [Planning].[ContainerItems] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerEntryProgress] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerEntryItems] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerEntryDates] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerEntryTimes] WHERE OwnerId=@Owner;
        DELETE [Planning].[EntryOutcomes] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerEntries] WHERE OwnerId=@Owner;
        DELETE [Planning].[HabitRecords] WHERE OwnerId=@Owner;
        DELETE [Planning].[HabitBooks] WHERE OwnerId=@Owner;
        DELETE [Planning].[EditorDrafts] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlanCompletions] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlanTimings] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlanHistoryProgress] WHERE OwnerId=@Owner;
        DELETE [Planning].[DailyPlanHistory] WHERE OwnerId=@Owner;
        DELETE [Planning].[RetiredPlanSources] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannedWorkoutSessions] WHERE OwnerId=@Owner;
        DELETE [Planning].[PermanentListDates] WHERE OwnerId=@Owner;
        DELETE [Planning].[AppointmentTransfers] WHERE OwnerId=@Owner;
        DELETE [Planning].[CalendarDayOverrides] WHERE OwnerId=@Owner;
        DELETE [Planning].[RoutineSchedules] WHERE OwnerId=@Owner;
        DELETE [Planning].[RoutineDateOverrides] WHERE OwnerId=@Owner;
        DELETE [Planning].[Routines] WHERE OwnerId=@Owner;
        DELETE [Planning].[Containers] WHERE OwnerId=@Owner;
        DELETE [Planning].[Steps] WHERE OwnerId=@Owner;
        DELETE [Planning].[Exercises] WHERE OwnerId=@Owner;
        DELETE [Planning].[CardioSessions] WHERE OwnerId=@Owner;
        DELETE [Planning].[PlannerSettings] WHERE OwnerId=@Owner;
        UPDATE [PlanningInternal].[DemoSessions] SET State='Purged',PurgedAtUtc=@Now WHERE Id=@Id AND OwnerId=@Owner;
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
    END TRY
    BEGIN CATCH
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
        THROW;
    END CATCH;
END;

