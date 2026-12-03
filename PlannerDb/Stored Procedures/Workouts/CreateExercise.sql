-- PlannerDb/Stored Procedures/Workouts/CreateExercise.sql
-- Account-owned exercise catalogue insertion/resolution shared by gym routines and strength logs.
-- Returns an identity instead of renaming historical exercise references.

CREATE PROCEDURE [Planning].[CreateExercise] @Name NVARCHAR(150), @Id INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        SET @Id = NULL;
        EXEC [PlanningInternal].[ResolveExercise] @Name=@Name, @Id=@Id OUTPUT;
        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
