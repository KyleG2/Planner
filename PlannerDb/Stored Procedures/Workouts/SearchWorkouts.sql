-- PlannerDb/Stored Procedures/Workouts/SearchWorkouts.sql
-- Paginated previous strength logs for the workout library and copy-source picker. Includes
-- unfinished/empty logs rather than applying the exercise-comparison history filter.

CREATE PROCEDURE [Planning].[SearchWorkouts] @Name NVARCHAR(150)=NULL, @Page INT=1, @PageSize INT=10
AS
BEGIN
    SET NOCOUNT ON;
    IF @Page<1 OR @PageSize NOT BETWEEN 1 AND 50 THROW 51500, 'Choose a valid page.', 1;
    DECLARE @Search NVARCHAR(310)=N'%'+REPLACE(REPLACE(REPLACE(REPLACE(COALESCE(@Name,N''),N'~',N'~~'),N'%',N'~%'),N'_',N'~_'),N'[',N'~[')+N'%';
    SELECT COUNT(*) AS [TotalCount] FROM [Planning].[Workouts] WHERE [Title] LIKE @Search ESCAPE N'~';
    SELECT [Id],[Title],[LocalDate],[CreatedOnUtc],[StartedAtUtc],[FinishedAtUtc],[LinkedRoutineName],
        CONVERT(BIT,CASE WHEN DATEADD(HOUR,24,[CreatedOnUtc])<=SYSUTCDATETIME() THEN 1 ELSE 0 END) AS [IsLocked], [IsFinalized]
    FROM [Planning].[Workouts] WHERE [Title] LIKE @Search ESCAPE N'~'
    ORDER BY [CreatedOnUtc] DESC,[Id] DESC OFFSET (CONVERT(BIGINT,@Page)-1)*@PageSize ROWS FETCH NEXT @PageSize ROWS ONLY;
END;
