/*
Purpose:
    Replaces the complete mixed-item order inside one container.
Important Id meaning:
    @ParentContainerId is Containers.Id, but every @Order.Id is ContainerItems.Id
    (a placement row). Do not pass the contained ContainerId, StepId, or
    ReferencedRoutineId. Containers, steps, and routine links all share this order.
Validation:
    The two EXISTS checks prove set equality: no supplied item belongs elsewhere,
    and no current sibling is omitted. ItemPositionList already prevents duplicate
    Ids and positions.
Two-stage update:
    Items first move to positive temporary positions above the current maximum,
    avoiding unique-index collisions during swaps, then receive final positions.
*/
CREATE PROCEDURE [Planning].[ReorderContainerItems]
    @ParentContainerId INT,
    @Order [Planning].[ItemPositionList] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Keep the sibling set and its owning graph stable for this transaction.
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;

        -- Confirm that the container is placed under a non-Gym root routine.
        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @OwningRoutineId OUTPUT;

        -- Reject a supplied placement Id that does not belong to this container.
        IF EXISTS
        (
            SELECT 1
            FROM @Order AS [requested]
            WHERE NOT EXISTS
            (
                SELECT 1
                FROM [Planning].[ContainerItems] AS [existing]
                WHERE [existing].[Id] = [requested].[Id]
                  AND [existing].[ParentContainerId] = @ParentContainerId
            )
        )
        -- Reject an existing sibling placement that was omitted from @Order.
        OR EXISTS
        (
            SELECT 1
            FROM [Planning].[ContainerItems] AS [existing]
            WHERE [existing].[ParentContainerId] = @ParentContainerId
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @Order AS [requested]
                  WHERE [requested].[Id] = [existing].[Id]
              )
        )
        BEGIN;
            THROW 51111, 'The order must contain every item belonging to the container exactly once.', 1;
        END;

        DECLARE @Offset INT =
        (
            SELECT ISNULL(MAX([Position]), 0)
            FROM [Planning].[ContainerItems] WITH (UPDLOCK, HOLDLOCK)
            WHERE [ParentContainerId] = @ParentContainerId
        );

        DECLARE @MaximumRequestedPosition INT =
        (
            SELECT ISNULL(MAX([Position]), 0)
            FROM @Order
        );

        IF CONVERT(BIGINT, @Offset) + @MaximumRequestedPosition > 2147483647
        BEGIN;
            THROW 51110, 'The requested positions exceed the supported integer range.', 1;
        END;

        UPDATE [item]
        SET [item].[Position] = @Offset + [requested].[Position]
        FROM [Planning].[ContainerItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[ParentContainerId] = @ParentContainerId;

        UPDATE [item]
        SET [item].[Position] = [requested].[Position]
        FROM [Planning].[ContainerItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[ParentContainerId] = @ParentContainerId;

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
