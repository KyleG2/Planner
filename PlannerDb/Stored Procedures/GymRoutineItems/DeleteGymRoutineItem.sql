/*
Purpose:
    Deletes one GymRoutineItems row and touches its owning routine.
Atomicity:
    The owner is identified before deletion and both changes share a transaction.
*/
CREATE PROCEDURE [Planning].[DeleteGymRoutineItem]
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @RoutineId INT;

        SELECT @RoutineId = [RoutineId]
        FROM [Planning].[GymRoutineItems]
        WHERE [Id] = @Id;

        IF @RoutineId IS NULL
        BEGIN
            THROW 51114, 'The requested gym routine item was not found.', 1;
        END;

        DELETE FROM [Planning].[GymRoutineItems]
        WHERE [Id] = @Id;

        UPDATE [Planning].[Routines]
        SET [ModifiedOn] = SYSUTCDATETIME()
        WHERE [Id] = @RoutineId;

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
