/*
Purpose:
    Renames an existing routine and records the modification time.
Scope:
    Routine type is deliberately not editable here. Converting types after items
    exist would require a separate compatibility-aware conversion operation.
*/
CREATE PROCEDURE [Planning].[UpdateRoutine]
    @Id INT,
    @Name NVARCHAR(150)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

    UPDATE [Planning].[Routines]
    SET
        [Name] = @Name,
        [ModifiedOn] = SYSUTCDATETIME()
    WHERE [Id] = @Id;

    IF @@ROWCOUNT = 0
    BEGIN
        THROW 51101, 'The requested routine was not found.', 1;
    END;
    COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
