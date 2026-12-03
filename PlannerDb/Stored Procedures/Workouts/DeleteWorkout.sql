-- PlannerDb/Stored Procedures/Workouts/DeleteWorkout.sql
-- Version-checked deletion of one workout and its owned item/set records. The normal 24-hour edit
-- deadline does not prevent this explicit delete operation.

CREATE PROCEDURE [Planning].[DeleteWorkout]
    @Id INT, @ExpectedVersion BINARY(8)
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        DECLARE @Version BINARY(8);
        SELECT @Version=[Version] FROM [Planning].[Workouts] WHERE [Id]=@Id;
        IF @Version IS NULL THROW 51503, 'The workout was not found.', 1;
        IF @ExpectedVersion IS NULL OR @ExpectedVersion<>@Version
            THROW 51501, 'This workout changed in another tab. Reload before deleting it.', 1;
        -- The 24-hour lock protects recorded values; explicitly deleting a log is still allowed.
        -- Foreign keys cascade only its items and sets, preserving the exercise catalogue.
        DELETE FROM [Planning].[Workouts] WHERE [Id]=@Id;
        COMMIT;
    END TRY
    BEGIN CATCH
        IF XACT_STATE()<>0 ROLLBACK;
        THROW;
    END CATCH;
END;
