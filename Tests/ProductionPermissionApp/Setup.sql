-- Fixed fictional SQL instance/database only; these credentials do not protect real data.
SET NOCOUNT ON;
SET XACT_ABORT ON;
USE [master];
IF DB_ID(N'Planner_Rehearsal_20261208_190000_AppTest') IS NULL OR
   SUSER_ID(N'PlannerFictionalWeb_20261208_190000') IS NOT NULL OR
   SUSER_ID(N'PlannerFictionalApi_20261208_190000') IS NOT NULL
    THROW 51000,'Fictional fixture prerequisites are not satisfied.',1;
BEGIN TRANSACTION;
CREATE LOGIN [PlannerFictionalWeb_20261208_190000] WITH PASSWORD=N'Fictional-Web-Only-20261208-Password!',CHECK_POLICY=OFF;
ALTER LOGIN [PlannerFictionalWeb_20261208_190000] DISABLE;
CREATE LOGIN [PlannerFictionalApi_20261208_190000] WITH PASSWORD=N'Fictional-Api-Only-20261208-Password!',CHECK_POLICY=OFF;
ALTER LOGIN [PlannerFictionalApi_20261208_190000] DISABLE;
USE [Planner_Rehearsal_20261208_190000_AppTest];
IF DB_NAME()<>N'Planner_Rehearsal_20261208_190000_AppTest' OR
   (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS
   (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN
       ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222'))
    THROW 51000,'Unexpected fictional fixture data.',1;
ALTER USER [PlannerWeb] WITH LOGIN=[PlannerFictionalWeb_20261208_190000];
ALTER USER [PlannerApi] WITH LOGIN=[PlannerFictionalApi_20261208_190000];
IF IS_ROLEMEMBER(N'db_owner',N'PlannerWeb')<>0 OR IS_ROLEMEMBER(N'db_owner',N'PlannerApi')<>0 OR
   IS_ROLEMEMBER(N'PlannerApplication',N'PlannerWeb')<>0 OR IS_ROLEMEMBER(N'PlannerApplication',N'PlannerApi')<>1
    THROW 51000,'Fictional runtime roles differ from production.',1;
COMMIT TRANSACTION;
PRINT 'Disabled fictional SQL logins mapped to the production-equivalent database users.';
