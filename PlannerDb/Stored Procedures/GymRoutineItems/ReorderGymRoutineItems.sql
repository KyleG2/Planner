/*
Purpose:
    Replaces the complete exercise-item order for one Gym routine.
Important Id meaning:
    @Order.Id is GymRoutineItems.Id. Every existing Gym item must appear exactly
    once; ItemPositionList prevents duplicate Ids and requested positions.
Two-stage update:
    Temporary positive positions above the current maximum prevent unique-index
    collisions during swaps before final positions are assigned.
*/
CREATE PROCEDURE [Planning].[ReorderGymRoutineItems]
    @RoutineId INT,
    @Order [Planning].[ItemPositionList] READONLY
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
            FROM [Planning].[Routines] AS [r]
            INNER JOIN [Planning].[RoutineTypes] AS [rt]
                ON [rt].[Id] = [r].[TypeId]
            WHERE [r].[Id] = @RoutineId
              AND [rt].[Code] = N'Gym'
        )
        BEGIN
            THROW 51115, 'The requested gym routine was not found.', 1;
        END;

        IF EXISTS
        (
            SELECT 1
            FROM @Order AS [requested]
            WHERE NOT EXISTS
            (
                SELECT 1
                FROM [Planning].[GymRoutineItems] AS [existing]
                WHERE [existing].[Id] = [requested].[Id]
                  AND [existing].[RoutineId] = @RoutineId
            )
        )
        OR EXISTS
        (
            SELECT 1
            FROM [Planning].[GymRoutineItems] AS [existing]
            WHERE [existing].[RoutineId] = @RoutineId
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @Order AS [requested]
                  WHERE [requested].[Id] = [existing].[Id]
              )
        )
        BEGIN
            THROW 51116, 'The order must contain every gym item exactly once.', 1;
        END;

        DECLARE @Offset INT =
        (
            SELECT ISNULL(MAX([Position]), 0)
            FROM [Planning].[GymRoutineItems] WITH (UPDLOCK, HOLDLOCK)
            WHERE [RoutineId] = @RoutineId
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
        FROM [Planning].[GymRoutineItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[RoutineId] = @RoutineId;

        UPDATE [item]
        SET [item].[Position] = [requested].[Position]
        FROM [Planning].[GymRoutineItems] AS [item]
        INNER JOIN @Order AS [requested]
            ON [requested].[Id] = [item].[Id]
        WHERE [item].[RoutineId] = @RoutineId;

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
