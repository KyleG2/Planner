-- Execute only against the named fictional fixture; outer transaction is rolled back.
SET NOCOUNT ON;
SET XACT_ABORT OFF;
SET ANSI_NULLS ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET QUOTED_IDENTIFIER ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;
IF DB_NAME()<>N'Planner_Rehearsal_20261208_170000_AppTest'
    THROW 51000,'Unexpected synthetic target.',1;
IF (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS
   (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN
    ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222'))
    THROW 51000,'Unexpected fictional accounts.',1;
EXECUTE AS USER=N'PlannerWeb';
SELECT TOP(0) Id FROM [Identity].[AspNetUsers];
UPDATE [Identity].[AspNetUsers] SET AccessFailedCount=AccessFailedCount WHERE 1=0;
DECLARE @denied BIT=0;
BEGIN TRY
    SELECT TOP(0) Id FROM [Planning].[Routines];
END TRY
BEGIN CATCH
    IF ERROR_NUMBER()=229 SET @denied=1; ELSE THROW;
END CATCH;
IF @denied<>1 THROW 51000,'Synthetic website could read planning records.',1;
REVERT;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
EXECUTE AS USER=N'PlannerApi';
SELECT TOP(0) Id FROM [Identity].[AspNetUsers];
UPDATE [Identity].[AspNetUsers] SET AccessFailedCount=AccessFailedCount WHERE 1=0;
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=NULL;
IF EXISTS(SELECT 1 FROM [Planning].[Routines]) THROW 51000,'Unowned access returned routines.',1;
EXEC [Planning].[GetWorkoutOptions];
DECLARE @owner UNIQUEIDENTIFIER='11111111-1111-4111-8111-111111111111';
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=@owner;
IF NOT EXISTS(SELECT 1 FROM [Planning].[Routines] WHERE Name=N'Synthetic routine one')
    THROW 51000,'The first fictional owner could not read its routine.',1;
IF EXISTS(SELECT 1 FROM [Planning].[Routines] WHERE Name=N'Synthetic routine two')
    THROW 51000,'The first fictional owner could read another owner.',1;
EXEC [Planning].[GetPlanState];
EXEC [Planning].[GetPlannerData];
EXEC [Planning].[GetScheduleData] @Start='2026-12-01',@End='2026-12-31';
EXEC [Planning].[GetWorkoutOptions];
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=NULL;
REVERT;
ROLLBACK TRANSACTION;
PRINT 'Limited fictional web and API users passed representative permission checks.';
