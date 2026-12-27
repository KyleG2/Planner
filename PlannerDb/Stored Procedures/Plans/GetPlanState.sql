-- PlannerDb/Stored Procedures/Plans/GetPlanState.sql
-- PlanRepository JSON snapshot for timing maps, dated completion paths and routine-linked workouts.
-- Business services combine it with source definitions to build expanded timing trees and daily
-- action cards.

CREATE PROCEDURE [Planning].[GetPlanState]
AS
BEGIN
    SET NOCOUNT ON;SET XACT_ABORT ON;
    BEGIN TRY
    BEGIN TRANSACTION;EXEC [PlanningInternal].[AcquireGraphMutationLock];
        -- Retain known outcomes before ordinary occurrence reads prune superseded progress.
        INSERT [Planning].[PlanHistoryProgress](Kind,Id,Origin,PathHash,Path,IsCompleted,CompletedAtUtc)
        SELECT p.Kind,p.Id,p.Origin,HASHBYTES('SHA2_256',p.Path),p.Path,1,p.CompletedAtUtc
        FROM [Planning].[PlanCompletions]p
        WHERE NOT EXISTS(SELECT 1 FROM [Planning].[PlanHistoryProgress]h WHERE h.Kind=p.Kind AND h.Id=p.Id AND h.Origin=p.Origin AND h.PathHash=HASHBYTES('SHA2_256',p.Path));

    SELECT (SELECT JSON_QUERY(COALESCE((SELECT Kind,Id,Version,JSON_QUERY(Times) Times FROM [Planning].[PlanTimings] FOR JSON PATH),N'[]')) Timings,
        JSON_QUERY(COALESCE((SELECT Kind,Id,Origin,Path,CompletedAtUtc,Sequence FROM [Planning].[PlanCompletions] FOR JSON PATH),N'[]')) Completions,
        JSON_QUERY(COALESCE((SELECT Id,LinkedRoutineId RoutineId,LocalDate [Date],CONVERT(BIT,CASE WHEN IsFinalized=1 AND COALESCE(CompletedAtUtc,FinishedAtUtc) IS NOT NULL THEN 1 ELSE 0 END) IsFinalized,COALESCE(CompletedAtUtc,FinishedAtUtc) FinishedAtUtc FROM [Planning].[Workouts] WHERE LinkedRoutineId IS NOT NULL ORDER BY CreatedOnUtc DESC,Id DESC FOR JSON PATH),N'[]')) Workouts
        ,JSON_QUERY(COALESCE((SELECT s.SessionKey,s.[Date],s.RoutineId,w.Id WorkoutId,CONVERT(BIT,CASE WHEN w.IsFinalized=1 AND COALESCE(w.CompletedAtUtc,w.FinishedAtUtc) IS NOT NULL THEN 1 ELSE 0 END) IsFinalized,COALESCE(w.CompletedAtUtc,w.FinishedAtUtc) FinishedAtUtc FROM [Planning].[PlannedWorkoutSessions]s JOIN [Planning].[Workouts]w ON w.Id=s.WorkoutId FOR JSON PATH),N'[]')) Sessions
        ,JSON_QUERY(COALESCE((SELECT links.EntryId,links.[Date],CONVERT(CHAR(5),links.[Time],108) [Time] FROM (
          SELECT p.EntryId,p.[Date],CASE WHEN p.OverrideTime=1 THEN p.[Time] WHEN JSON_VALUE(e.ScheduleOptions,'$.sameTimeEveryDay')='false' THEN
            (SELECT [start] FROM OPENJSON(e.ScheduleOptions,'$.times') WITH(weekday INT,[start] TIME(0)) WHERE weekday=DATEDIFF(DAY,'19000101',p.[Date])%7)
            ELSE PlanningInternal.AssignmentClock(e.ScheduleOptions,p.[Date],TRY_CONVERT(TIME(0),JSON_VALUE(e.ScheduleOptions,'$.time'))) END [Time]
          FROM Planning.PermanentListDates p JOIN Planning.PlannerEntries e ON e.Id=p.EntryId AND e.[Type]='P'
          UNION ALL
          SELECT e.Id,d.[Date],CASE WHEN JSON_VALUE(e.ScheduleOptions,'$.sameTimeEveryDay')='false' THEN
            (SELECT [start] FROM OPENJSON(e.ScheduleOptions,'$.times') WITH(weekday INT,[start] TIME(0)) WHERE weekday=DATEDIFF(DAY,'19000101',d.[Date])%7)
            ELSE PlanningInternal.AssignmentClock(e.ScheduleOptions,d.[Date],TRY_CONVERT(TIME(0),JSON_VALUE(e.ScheduleOptions,'$.time'))) END
          FROM Planning.PlannerEntries e CROSS APPLY (SELECT CONVERT(DATE,SYSDATETIMEOFFSET() AT TIME ZONE 'GMT Standard Time') today) clock
          CROSS APPLY GENERATE_SERIES(0,DATEDIFF(DAY,clock.today,EOMONTH(DATEADD(MONTH,24,clock.today)))) n
          CROSS APPLY (SELECT DATEADD(DAY,n.value,clock.today) [Date]) d
          WHERE e.[Type]='P' AND JSON_VALUE(e.ScheduleOptions,'$.repeat')='true' AND d.[Date]>=e.RuleFrom AND PlanningInternal.AssignmentMatches(e.ScheduleOptions,d.[Date])=1
            AND NOT EXISTS(SELECT 1 FROM Planning.PermanentListDates p WHERE p.EntryId=e.Id AND p.[Date]=d.[Date])
            AND NOT EXISTS(SELECT 1 FROM Planning.PlannerEntryDates x WHERE x.EntryId=e.Id AND x.[Date]=d.[Date] AND x.IsIncluded=0)
         ) links FOR JSON PATH),N'[]')) PermanentDates
        ,JSON_QUERY(COALESCE((SELECT Kind,Id,Origin,Path,IsCompleted,CompletedAtUtc FROM [Planning].[PlanHistoryProgress]FOR JSON PATH),N'[]')) HistoricalProgress
        FOR JSON PATH,WITHOUT_ARRAY_WRAPPER);
    COMMIT;
    END TRY
    BEGIN CATCH IF XACT_STATE()<>0 ROLLBACK;THROW;END CATCH;
END;
