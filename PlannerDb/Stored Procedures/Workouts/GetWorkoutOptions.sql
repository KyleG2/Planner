-- PlannerDb/Stored Procedures/Workouts/GetWorkoutOptions.sql
-- Exercise catalogue and gym-routine choices for MVC workout/routine selectors. All private rows
-- remain filtered by the current SQL owner context.

CREATE PROCEDURE [Planning].[GetWorkoutOptions]
AS
BEGIN
    SET NOCOUNT ON;
    SELECT [Id],[Name] FROM [Planning].[Exercises] ORDER BY [Name],[Id];
    SELECT [r].[Id],[r].[Name],CONVERT(BIT,1) AS [IsAvailable]
    FROM [Planning].[Routines] [r] JOIN [Planning].[RoutineTypes] [t] ON [t].[Id]=[r].[TypeId] WHERE [t].[Code]=N'Gym'
    UNION ALL
    SELECT [w].[LinkedRoutineId],MAX([w].[LinkedRoutineName]),CONVERT(BIT,0)
    FROM [Planning].[Workouts] [w] WHERE [w].[LinkedRoutineId] IS NOT NULL AND NOT EXISTS(SELECT 1 FROM [Planning].[Routines] [r] WHERE [r].[Id]=[w].[LinkedRoutineId])
    GROUP BY [w].[LinkedRoutineId]
    ORDER BY [Name];
END;
