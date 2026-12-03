-- PlannerDb/Stored Procedures/Habits/HabitState.sql
-- HabitRepository snapshot read for books, JSON definitions, dated records and planner/workout
-- signals. Requires the caller transaction and shares the graph mutation lock through business
-- evaluation and subsequent record writes.

CREATE PROCEDURE [Planning].[HabitState]
AS
BEGIN
    SET NOCOUNT ON;
    -- The repository owns this transaction through evaluation and writes. All
    -- sources use the same graph lock, so automatic values cannot use stale sources.
    IF @@TRANCOUNT=0 THROW 51000,'A transaction is required.',1;
    EXEC [PlanningInternal].[AcquireGraphMutationLock];
    DECLARE @Planner TABLE(Data NVARCHAR(MAX));
    INSERT @Planner EXEC [Planning].[GetPlannerData];
    SELECT (
        SELECT JSON_QUERY((SELECT Data FROM @Planner)) Planner,
        JSON_QUERY(COALESCE((SELECT b.Id,b.[Month],b.Title,b.TimeZoneId,b.ModifiedOnUtc,b.Version,JSON_QUERY(b.Definitions) Definitions,
            JSON_QUERY(COALESCE((SELECT HabitId,[Date],[Value],AutoState,Version FROM [Planning].[HabitRecords] WHERE BookId=b.Id FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Records
            FROM [Planning].[HabitBooks] b FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Books,
        JSON_QUERY(COALESCE((SELECT Id,[Name] FROM [Planning].[Exercises] ORDER BY [Name] FOR JSON PATH),N'[]')) Exercises,
        JSON_QUERY(COALESCE((SELECT signals.[Date],signals.Kind,signals.ExerciseId FROM (SELECT w.LocalDate AS [Date],CAST('strength' AS VARCHAR(10)) AS Kind,i.ExerciseId
            FROM [Planning].[Workouts] w JOIN [Planning].[WorkoutItems] i ON i.WorkoutId=w.Id
            WHERE w.LocalDate>=DATEADD(DAY,-8,CONVERT(DATE,SYSUTCDATETIME())) AND EXISTS(SELECT 1 FROM [Planning].[WorkoutSets] s WHERE s.WorkoutId=w.Id AND s.ItemId=i.Id AND s.Reps>0)
            UNION SELECT LocalDate,'cardio',NULL FROM [Planning].[CardioSessions]
            WHERE LocalDate>=DATEADD(DAY,-8,CONVERT(DATE,SYSUTCDATETIME())) AND DurationSeconds>0) signals
            FOR JSON PATH,INCLUDE_NULL_VALUES),N'[]')) Workouts
        FOR JSON PATH,WITHOUT_ARRAY_WRAPPER,INCLUDE_NULL_VALUES
    );
END;
