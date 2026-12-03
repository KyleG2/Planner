/*
Purpose:
    Moves existing container content to a routine or container parent.
Identity:
    Containers.Id remains stable, but the old placement row is deleted and a new
    RoutineItems/ContainerItems row is created; @ItemId returns that new placement.
Safety:
    Requires exactly one existing placement, validates the destination, and checks
    that the container cannot already reach the new parent (which would form a
    cycle). @Position must currently be vacant; siblings are not shifted here.
*/
CREATE PROCEDURE [Planning].[MoveContainer]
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
            FROM [Planning].[Containers]
            WHERE [Id] = @Id
        )
        BEGIN;
            THROW 51103, 'The requested container was not found.', 1;
        END;

        DECLARE @SourceRoutineId INT;
        DECLARE @DestinationRoutineId INT;
        DECLARE @PlacementCount INT;

        -- Find ROOT routine
        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @ContainerId = @Id,
            @RoutineId = @SourceRoutineId OUTPUT;

        -- Validate proposed new parent
        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @DestinationRoutineId OUTPUT;

        -- Assert there are no loops in the graph
        EXECUTE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @ChildContainerId = @Id;

        SELECT @PlacementCount =
            (SELECT COUNT(*) FROM [Planning].[RoutineItems] WHERE [ContainerId] = @Id) +
            (SELECT COUNT(*) FROM [Planning].[ContainerItems] WHERE [ContainerId] = @Id);

        IF @PlacementCount <> 1
        BEGIN;
            THROW 51105, 'The container must have exactly one placement before it can be moved.', 1;
        END;

        DELETE FROM [Planning].[RoutineItems]
        WHERE [ContainerId] = @Id;

        DELETE FROM [Planning].[ContainerItems]
        WHERE [ContainerId] = @Id;

        IF @ParentRoutineId IS NOT NULL
        BEGIN
            INSERT INTO [Planning].[RoutineItems]
            (
                [ParentRoutineId],
                [ContainerId],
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
                [ContainerId],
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
