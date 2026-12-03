/*
Purpose:
    Finds the root routine that owns one container or step by walking upward
    through its single placement and any parent-container placements.
Parameters:
    Supply exactly one of @ContainerId or @StepId. @RoutineId is the output.
Integrity checks:
    Throws when content has zero/multiple placements or the chain exceeds 256
    containers, since those conditions indicate orphaned, duplicated, or cyclic
    ownership data. Routine references are not ownership edges and are ignored.
*/
CREATE PROCEDURE [PlanningInternal].[ResolveOwningRoutineId]
    @ContainerId INT = NULL,
    @StepId INT = NULL,
    @RoutineId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    SET @RoutineId = NULL;

    IF (CASE WHEN @ContainerId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @StepId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN
        THROW 51002, 'Specify exactly one container or step.', 1;
    END;

    DECLARE @CurrentContainerId INT = @ContainerId;
    DECLARE @RoutinePlacementCount INT;
    DECLARE @ContainerPlacementCount INT;
    DECLARE @Depth INT = 0;

    IF @StepId IS NOT NULL
    BEGIN
        SELECT @RoutinePlacementCount = COUNT(*)
        FROM [Planning].[RoutineItems]
        WHERE [StepId] = @StepId;

        SELECT @ContainerPlacementCount = COUNT(*)
        FROM [Planning].[ContainerItems]
        WHERE [StepId] = @StepId;

        IF @RoutinePlacementCount + @ContainerPlacementCount <> 1
        BEGIN
            THROW 51003, 'The step must have exactly one placement.', 1;
        END;

        IF @RoutinePlacementCount = 1
        BEGIN
            SELECT @RoutineId = [ParentRoutineId]
            FROM [Planning].[RoutineItems]
            WHERE [StepId] = @StepId;
        END
        ELSE
        BEGIN
            SELECT @CurrentContainerId = [ParentContainerId]
            FROM [Planning].[ContainerItems]
            WHERE [StepId] = @StepId;
        END;
    END;

    WHILE @RoutineId IS NULL
    BEGIN
        SET @Depth += 1;

        IF @Depth > 256
        BEGIN
            THROW 51004, 'The container hierarchy is too deep or contains a cycle.', 1;
        END;

        IF NOT EXISTS
        (
            SELECT 1
            FROM [Planning].[Containers]
            WHERE [Id] = @CurrentContainerId
        )
        BEGIN
            THROW 51005, 'The requested container was not found.', 1;
        END;

        SELECT @RoutinePlacementCount = COUNT(*)
        FROM [Planning].[RoutineItems]
        WHERE [ContainerId] = @CurrentContainerId;

        SELECT @ContainerPlacementCount = COUNT(*)
        FROM [Planning].[ContainerItems]
        WHERE [ContainerId] = @CurrentContainerId;

        IF @RoutinePlacementCount + @ContainerPlacementCount <> 1
        BEGIN
            THROW 51006, 'The container must have exactly one placement.', 1;
        END;

        IF @RoutinePlacementCount = 1
        BEGIN
            SELECT @RoutineId = [ParentRoutineId]
            FROM [Planning].[RoutineItems]
            WHERE [ContainerId] = @CurrentContainerId;
        END
        ELSE
        BEGIN
            SELECT @CurrentContainerId = [ParentContainerId]
            FROM [Planning].[ContainerItems]
            WHERE [ContainerId] = @CurrentContainerId;
        END;
    END;
END;
