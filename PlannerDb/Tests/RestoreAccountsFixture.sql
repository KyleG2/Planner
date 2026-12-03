-- A disposable clone; deliberately fails if it already exists. No REPLACE.
IF DB_ID(N'PlannerAccountsTests') IS NOT NULL THROW 51000,'PlannerAccountsTests already exists; inspect it before restoring.',1;
RESTORE DATABASE [PlannerAccountsTests]
FROM DISK=N'C:\CODING PROJECTS\MVC web app\Planner\PlannerDb\bin\PlannerDb-before-refinements-20260919-b762d31a.bak'
WITH MOVE N'PlannerDb' TO N'C:\CODING PROJECTS\MVC web app\Planner\PlannerDb\bin\PlannerAccountsTests.mdf',
     MOVE N'PlannerDb_log' TO N'C:\CODING PROJECTS\MVC web app\Planner\PlannerDb\bin\PlannerAccountsTests_log.ldf';
