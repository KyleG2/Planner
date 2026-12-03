/*
Purpose:
    Updates step text without moving the step.
Ownership:
    Resolves and touches the root owning routine. The graph lock keeps placement
    stable while ownership is resolved and the content is changed.
*/
CREATE PROCEDURE [Planning].[UpdateStep]
    @Id INT,
    @Text NVARCHAR(75)
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @StepId = @Id,
            @RoutineId = @OwningRoutineId OUTPUT;

        UPDATE [Planning].[Steps]
        SET [Text] = @Text
        WHERE [Id] = @Id;

        IF @@ROWCOUNT = 0
        BEGIN
            THROW 51104, 'The requested step was not found.', 1;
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
