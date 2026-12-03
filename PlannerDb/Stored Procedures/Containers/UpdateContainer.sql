/*
Purpose:
    Renames container content without changing its parent or position.
Ownership:
    Resolves the root owning routine so its ModifiedOn value is updated. A graph
    lock prevents the placement from moving while that ownership is resolved.
*/
CREATE PROCEDURE [Planning].[UpdateContainer]
    @Id INT,
    @Name NVARCHAR(75)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @ContainerId = @Id,
            @RoutineId = @OwningRoutineId OUTPUT;

        UPDATE [Planning].[Containers]
        SET [Name] = @Name
        WHERE [Id] = @Id;

        IF @@ROWCOUNT = 0
        BEGIN
            THROW 51103, 'The requested container was not found.', 1;
        END;

        UPDATE [Planning].[Routines]
        SET [ModifiedOn] = SYSUTCDATETIME()
        WHERE [Id] = @OwningRoutineId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
        BEGIN
            ROLLBACK TRANSACTION;
        END;

        THROW;
    END CATCH;
END;
