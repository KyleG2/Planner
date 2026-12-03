/*
Purpose:
    Moves an existing step to a routine or container parent.
Identity:
    Steps.Id remains stable. Moving deletes the old placement and creates a new
    one, returned as @ItemId. @Position must be vacant; no siblings are shifted.
Cycle note:
    Steps are leaf nodes, so moving one cannot create a graph cycle. Parent type
    and exactly-one-placement rules are still validated under the graph lock.
*/
CREATE PROCEDURE [Planning].[MoveStep]
    @Id INT,
    @Position INT,
    @ParentRoutineId INT = NULL,
    @ParentContainerId INT = NULL,
    @ItemId INT OUTPUT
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

        DECLARE @SourceRoutineId INT;
        DECLARE @DestinationRoutineId INT;
        DECLARE @PlacementCount INT;

        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @StepId = @Id,
            @RoutineId = @SourceRoutineId OUTPUT;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @DestinationRoutineId OUTPUT;

        SELECT @PlacementCount =
            (SELECT COUNT(*) FROM [Planning].[RoutineItems] WHERE [StepId] = @Id) +
            (SELECT COUNT(*) FROM [Planning].[ContainerItems] WHERE [StepId] = @Id);

        IF @PlacementCount <> 1
        BEGIN
            THROW 51106, 'The step must have exactly one placement before it can be moved.', 1;
        END;

        DELETE FROM [Planning].[RoutineItems]
        WHERE [StepId] = @Id;

        DELETE FROM [Planning].[ContainerItems]
        WHERE [StepId] = @Id;

        IF @ParentRoutineId IS NOT NULL
        BEGIN
            INSERT INTO [Planning].[RoutineItems]
            (
                [ParentRoutineId],
                [StepId],
                [Position]
            )
            VALUES
            (
                @ParentRoutineId,
                @Id,
                @Position
            );
        END
        ELSE
        BEGIN
            INSERT INTO [Planning].[ContainerItems]
            (
                [ParentContainerId],
                [StepId],
                [Position]
            )
            VALUES
            (
                @ParentContainerId,
                @Id,
                @Position
            );
        END;

        SET @ItemId = CONVERT(INT, SCOPE_IDENTITY());

        UPDATE [Planning].[Routines]
        SET [ModifiedOn] = SYSUTCDATETIME()
        WHERE [Id] IN (@SourceRoutineId, @DestinationRoutineId);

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
