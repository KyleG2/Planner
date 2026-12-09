-- Fictional LocalDB fixture only. Keep test logins disabled and retain the fixture.
USE master;
IF CONVERT(INT,SERVERPROPERTY('IsLocalDB'))<>1 OR DB_ID(N'Planner_Rehearsal_20261208_200001_CopyTest') IS NULL
    THROW 51000, 'The fictional LocalDB fixture is not available.', 1;
IF SUSER_ID(N'Planner_IntegrityFixture_20261208_Web') IS NOT NULL OR SUSER_ID(N'Planner_IntegrityFixture_20261208_Api') IS NOT NULL
    THROW 51000, 'A fictional login already exists.', 1;
CREATE LOGIN [Planner_IntegrityFixture_20261208_Web] WITH PASSWORD=N'FixtureOnly-NoRealAccount-1!', CHECK_POLICY=OFF;
CREATE LOGIN [Planner_IntegrityFixture_20261208_Api] WITH PASSWORD=N'FixtureOnly-NoRealAccount-2!', CHECK_POLICY=OFF;
ALTER LOGIN [Planner_IntegrityFixture_20261208_Web] DISABLE;
ALTER LOGIN [Planner_IntegrityFixture_20261208_Api] DISABLE;
USE [Planner_Rehearsal_20261208_200001_CopyTest];
IF (SELECT user_access_desc FROM sys.databases WHERE database_id=DB_ID())<>N'RESTRICTED_USER'
    THROW 51000, 'The fictional fixture is not restricted.', 1;
IF (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS
 (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222'))
    THROW 51000, 'The fixture accounts are unexpected.', 1;
ALTER USER [PlannerWeb] WITH LOGIN=[Planner_IntegrityFixture_20261208_Web];
ALTER USER [PlannerApi] WITH LOGIN=[Planner_IntegrityFixture_20261208_Api];
