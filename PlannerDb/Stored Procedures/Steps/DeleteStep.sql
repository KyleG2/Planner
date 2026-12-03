/*
Purpose:
    Deletes an owned step, including whichever item table currently places it.
Safety:
    The root routine is resolved before deletion, both possible placement tables
    are cleared defensively, and the entire change is atomic under the graph lock.
*/
CREATE PROCEDURE [Planning].[DeleteStep]
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        IF NOT EXISTS
        (
            SELECT 1
            FROM [Planning].[Steps]
            WHERE [Id] = @Id
        )
        BEGIN
            THROW 51104, 'The requested step was not found.', 1;
        END;

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @StepId = @Id,
            @RoutineId = @OwningRoutineId OUTPUT;

        DELETE FROM [Planning].[RoutineItems]
        WHERE [StepId] = @Id;

        DELETE FROM [Planning].[ContainerItems]
        WHERE [StepId] = @Id;

        DELETE FROM [Planning].[Steps]
        WHERE [Id] = @Id;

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
