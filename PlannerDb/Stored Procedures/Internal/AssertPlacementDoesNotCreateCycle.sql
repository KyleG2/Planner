/*
Purpose:
    Rejects a proposed Parent -> Child routine/container edge when the Child can
    already reach the Parent through existing outgoing edges.
Graph model:
    Routines and containers are traversable nodes; steps are leaves and need not
    be visited. Both RoutineItems and ContainerItems are followed, so mixed loops
    such as Routine -> Container -> Routine are detected.
Algorithm:
    @ToVisit is the work queue and @Visited prevents repeat work. The 10,000-node
    guard limits damage from unexpectedly large/corrupted data. Public callers
    acquire the graph mutation lock first to make the check race-safe.
*/
CREATE PROCEDURE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
    @ParentRoutineId INT = NULL,
    @ParentContainerId INT = NULL,
    @ChildRoutineId INT = NULL,
    @ChildContainerId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF (CASE WHEN @ParentRoutineId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @ParentContainerId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN;
        THROW 51010, 'Specify exactly one parent graph node.', 1;
    END;

    IF (CASE WHEN @ChildRoutineId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @ChildContainerId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN;
        THROW 51011, 'Specify exactly one child graph node.', 1;
    END;

    DECLARE @ToVisit TABLE
    (
        [NodeType] CHAR(1) NOT NULL,
        [NodeId] INT NOT NULL,
        PRIMARY KEY ([NodeType], [NodeId])
    );

    DECLARE @Visited TABLE
    (
        [NodeType] CHAR(1) NOT NULL,
        [NodeId] INT NOT NULL,
        PRIMARY KEY ([NodeType], [NodeId])
    );

    INSERT INTO @ToVisit ([NodeType], [NodeId])
    VALUES
    (
        CASE WHEN @ChildRoutineId IS NOT NULL THEN 'R' ELSE 'C' END,
        COALESCE(@ChildRoutineId, @ChildContainerId)
    );

    DECLARE @NodeType CHAR(1);
    DECLARE @NodeId INT;

    WHILE EXISTS (SELECT 1 FROM @ToVisit)
    BEGIN
        SELECT TOP (1)
            @NodeType = [NodeType],
            @NodeId = [NodeId]
        FROM @ToVisit
        ORDER BY [NodeType], [NodeId];

        DELETE FROM @ToVisit
        WHERE [NodeType] = @NodeType
          AND [NodeId] = @NodeId;

        IF (@NodeType = 'R' AND @NodeId = @ParentRoutineId)
           OR (@NodeType = 'C' AND @NodeId = @ParentContainerId)
        BEGIN;
            THROW 51012, 'This placement would create a routine/container cycle.', 1;
        END;

        IF NOT EXISTS
        (
            SELECT 1
            FROM @Visited
            WHERE [NodeType] = @NodeType
              AND [NodeId] = @NodeId
        )
        BEGIN
            INSERT INTO @Visited ([NodeType], [NodeId])
            VALUES (@NodeType, @NodeId);

            IF (SELECT COUNT(*) FROM @Visited) > 10000
            BEGIN;
                THROW 51013, 'The planning graph is too large to validate safely.', 1;
            END;

            IF @NodeType = 'R'
            BEGIN
                INSERT INTO @ToVisit ([NodeType], [NodeId])
                SELECT [candidate].[NodeType], [candidate].[NodeId]
                FROM
                (
                    SELECT 'C' AS [NodeType], [ContainerId] AS [NodeId]
                    FROM [Planning].[RoutineItems]
                    WHERE [ParentRoutineId] = @NodeId
                      AND [ContainerId] IS NOT NULL

                    UNION

                    SELECT 'R', [ReferencedRoutineId]
                    FROM [Planning].[RoutineItems]
                    WHERE [ParentRoutineId] = @NodeId
                      AND [ReferencedRoutineId] IS NOT NULL
                ) AS [candidate]
                WHERE NOT EXISTS
                (
                    SELECT 1
                    FROM @Visited AS [visited]
                    WHERE [visited].[NodeType] = [candidate].[NodeType]
                      AND [visited].[NodeId] = [candidate].[NodeId]
                )
                  AND NOT EXISTS
                (
                    SELECT 1
                    FROM @ToVisit AS [pending]
                    WHERE [pending].[NodeType] = [candidate].[NodeType]
                      AND [pending].[NodeId] = [candidate].[NodeId]
                );
            END
            ELSE
            BEGIN
                INSERT INTO @ToVisit ([NodeType], [NodeId])
                SELECT [candidate].[NodeType], [candidate].[NodeId]
                FROM
                (
                    SELECT 'C' AS [NodeType], [ContainerId] AS [NodeId]
                    FROM [Planning].[ContainerItems]
                    WHERE [ParentContainerId] = @NodeId
                      AND [ContainerId] IS NOT NULL

                    UNION

                    SELECT 'R', [ReferencedRoutineId]
                    FROM [Planning].[ContainerItems]
                    WHERE [ParentContainerId] = @NodeId
                      AND [ReferencedRoutineId] IS NOT NULL
                ) AS [candidate]
                WHERE NOT EXISTS
                (
                    SELECT 1
                    FROM @Visited AS [visited]
                    WHERE [visited].[NodeType] = [candidate].[NodeType]
                      AND [visited].[NodeId] = [candidate].[NodeId]
                )
                  AND NOT EXISTS
                (
                    SELECT 1
                    FROM @ToVisit AS [pending]
                    WHERE [pending].[NodeType] = [candidate].[NodeType]
                      AND [pending].[NodeId] = [candidate].[NodeId]
                );
            END;
        END;
    END;
END;
