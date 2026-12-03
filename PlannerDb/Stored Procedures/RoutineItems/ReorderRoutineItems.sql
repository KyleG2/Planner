/*
Purpose:
    Replaces the complete top-level item order for one routine.
Important Id meaning:
    @Order.Id is RoutineItems.Id (the placement Id), not ContainerId, StepId, or
    ReferencedRoutineId. Every current sibling must appear exactly once.
Two-stage update:
    Items first move above the current maximum Position, avoiding transient unique
    index collisions during swaps, then receive their requested final positions.
    UPDLOCK/HOLDLOCK and the graph lock keep the sibling set stable throughout.
*/
CREATE PROCEDURE [Planning].[ReorderRoutineItems]
    @ParentRoutineId INT,
    @Order [Planning].[ItemPositionList] READONLY
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @OwningRoutineId = @OwningRoutineId OUTPUT;

        IF EXISTS
        (
            SELECT 1
            FROM @Order AS [requested]
            WHERE NOT EXISTS
            (
                SELECT 1
                FROM [Planning].[RoutineItems] AS [existing]
                WHERE [existing].[Id] = [requested].[Id]
                  AND [existing].[ParentRoutineId] = @ParentRoutineId
            )
        )
        OR EXISTS
        (
            SELECT 1
            FROM [Planning].[RoutineItems] AS [existing]
            WHERE [existing].[ParentRoutineId] = @ParentRoutineId
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @Order AS [requested]
                  WHERE [requested].[Id] = [existing].[Id]
              )
        )
        BEGIN
            THROW 51109, 'The order must contain every item belonging to the routine exactly once.', 1;
        END;

        DECLARE @Offset INT =
        (
            SELECT ISNULL(MAX([Position]), 0)
            FROM [Planning].[RoutineItems] WITH (UPDLOCK, HOLDLOCK)
            WHERE [ParentRoutineId] = @ParentRoutineId
        );

        DECLARE @MaximumRequestedPosition INT =
        (
            SELECT ISNULL(MAX([Position]), 0)
            FROM @Order
        );

        IF CONVERT(BIGINT, @Offset) + @MaximumRequestedPosition > 2147483647
        BEGIN
            THROW 51110, 'The requested positions exceed the supported integer range.', 1;
        END;

        UPDATE [item]
        SET [item].[Position] = @Offset + [requested].[Position]
        FROM [Planning].[RoutineItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[ParentRoutineId] = @ParentRoutineId;

        UPDATE [item]
        SET [item].[Position] = [requested].[Position]
        FROM [Planning].[RoutineItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[ParentRoutineId] = @ParentRoutineId;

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
