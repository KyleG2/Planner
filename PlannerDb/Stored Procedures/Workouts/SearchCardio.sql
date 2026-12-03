-- PlannerDb/Stored Procedures/Workouts/SearchCardio.sql
-- Paginated cardio history plus activity-filter choices for CardioRepository. Returns metadata and
-- choice/session result sets for the browser history view.

CREATE PROCEDURE [Planning].[SearchCardio] @Activity NVARCHAR(75)=NULL,@Page INT=NULL
AS
BEGIN
    SET NOCOUNT ON;
    IF @Page<1 THROW 51500,'Choose a valid page.',1;
    DECLARE @Count INT=(SELECT COUNT(*) FROM [Planning].[CardioSessions] WHERE @Activity IS NULL OR Activity=@Activity);
    DECLARE @Pages INT=CASE WHEN @Count=0 THEN 1 ELSE CEILING(@Count/15.0) END;
    SET @Page=CASE WHEN @Page IS NULL THEN 1 WHEN @Page>@Pages THEN @Pages ELSE @Page END;
    SELECT @Count AS TotalCount,@Page AS PageNumber,@Pages AS TotalPages;
    SELECT DISTINCT Activity FROM [Planning].[CardioSessions] ORDER BY Activity;
    SELECT *,DATEADD(DAY,1,CreatedOnUtc) AS LocksAtUtc,SYSUTCDATETIME() AS ServerNowUtc FROM [Planning].[CardioSessions]
    WHERE @Activity IS NULL OR Activity=@Activity ORDER BY CreatedOnUtc DESC,Id DESC OFFSET (@Page-1)*15 ROWS FETCH NEXT 15 ROWS ONLY;
END;
