SET QUOTED_IDENTIFIER ON;
SET ANSI_NULLS ON;
-- Run only in the disposable account test database. No user credentials are used.
IF DB_NAME()<>N'PlannerAccountsTests' THROW 51000,'Use PlannerAccountsTests for this fixture.',1;
SET NOCOUNT ON;
IF DATABASE_PRINCIPAL_ID(N'PlannerOwnerIsolationTest') IS NULL CREATE USER [PlannerOwnerIsolationTest] WITHOUT LOGIN;
ALTER ROLE [PlannerApplication] ADD MEMBER [PlannerOwnerIsolationTest];
DECLARE @OwnerA UNIQUEIDENTIFIER=NEWID(),@OwnerB UNIQUEIDENTIFIER=NEWID(),@A INT,@B INT,@Item INT,@Denied BIT=0;
EXEC [PlanningInternal].[ProvisionOwner] @OwnerA,0;
EXEC [Planning].[CreateRoutine] N'Owner A fixture',N'Regular',@A OUTPUT;
EXEC [PlanningInternal].[ProvisionOwner] @OwnerB,0;
EXEC [Planning].[CreateRoutine] N'Owner B fixture',N'Regular',@B OUTPUT;
IF EXISTS(SELECT 1 FROM Planning.Routines WHERE Id=@A) THROW 51000,'RLS exposed another owner.',1;
PRINT 'PASS: row filtering under the database owner';
EXECUTE AS USER=N'PlannerOwnerIsolationTest';
BEGIN TRY
    SELECT TOP(1) Id FROM Planning.Routines;
END TRY BEGIN CATCH IF ERROR_NUMBER()=229 SET @Denied=1; ELSE THROW; END CATCH;
IF @Denied=0 BEGIN REVERT; THROW 51000,'Runtime role unexpectedly has table access.',1; END;
PRINT 'PASS: runtime role cannot read planning tables directly';
-- This exercises the protected source snapshot through the procedure ownership chain.
BEGIN TRANSACTION;
DECLARE @Snapshot TABLE(Data NVARCHAR(MAX));
-- HabitState itself uses INSERT EXEC, so execute directly rather than nesting another INSERT EXEC.
EXEC Planning.HabitState;
COMMIT;
PRINT 'PASS: runtime role can execute the habit snapshot';
SET @Denied=0;
BEGIN TRY
    EXEC Planning.AddRoutineReference @A,1,@B,NULL,@Item OUTPUT;
END TRY BEGIN CATCH IF ERROR_NUMBER()=51102 SET @Denied=1; ELSE BEGIN REVERT; THROW; END; END CATCH;
REVERT;
IF @Denied=0 THROW 51000,'Another owner routine was linked.',1;
PRINT 'PASS: routine linking cannot cross owners';
-- Composite FKs protect ownership even if a future procedure forgets a lookup.
SET @Denied=0;
SET XACT_ABORT OFF;
BEGIN TRY
    INSERT Planning.RoutineItems(ParentRoutineId,ReferencedRoutineId,Position) VALUES(@B,@A,1);
END TRY BEGIN CATCH IF ERROR_NUMBER()=547 SET @Denied=1; ELSE THROW; END CATCH;
IF @Denied=0 THROW 51000,'The ownership foreign key accepted a cross-owner reference.',1;
PRINT 'PASS: composite foreign key rejects cross-owner references';
DELETE Planning.Routines WHERE Id=@B;
DELETE Planning.PlannerSettings WHERE Id=1;
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=@OwnerA;
DELETE Planning.Routines WHERE Id=@A;
DELETE Planning.PlannerSettings WHERE Id=1;
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=NULL;
IF EXISTS(SELECT 1 FROM Planning.Routines) THROW 51000,'Missing owner did not fail closed.',1;
PRINT 'PASS: missing owner returns no private rows';
