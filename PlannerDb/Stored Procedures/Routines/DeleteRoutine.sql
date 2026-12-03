/*
Purpose:
    Deletes a routine, all content it owns, and every incoming reference to it.
Ownership semantics:
    Owned root steps and the complete owned container/step subtree are deleted.
    Outgoing routine-reference rows are deleted but their target routines remain.
    Incoming RoutineItems/ContainerItems links are removed before the routine row.
Safety:
    The graph lock serialises topology changes; the transaction makes collection
    and deletion atomic. Placement rows are removed before FK-protected content.
*/
CREATE PROCEDURE [Planning].[DeleteRoutine]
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
            FROM [Planning].[Routines]
            WHERE [Id] = @Id
        )
        BEGIN
            THROW 51101, 'The requested routine was not found.', 1;
        END;

        EXEC [PlanningInternal].[ArchivePlanSource]N'R',@Id;

        DECLARE @Containers TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        DECLARE @Steps TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        INSERT INTO @Containers ([Id])
        SELECT [ContainerId]
        FROM [Planning].[RoutineItems]
        WHERE [ParentRoutineId] = @Id
          AND [ContainerId] IS NOT NULL;

        WHILE 1 = 1
        BEGIN
            INSERT INTO @Containers ([Id])
            SELECT DISTINCT [item].[ContainerId]
            FROM [Planning].[ContainerItems] AS [item]
            INNER JOIN @Containers AS [parent]
                ON [parent].[Id] = [item].[ParentContainerId]
            WHERE [item].[ContainerId] IS NOT NULL
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @Containers AS [known]
                  WHERE [known].[Id] = [item].[ContainerId]
              );

            IF @@ROWCOUNT = 0
            BEGIN
                BREAK;
            END;
        END;

        INSERT INTO @Steps ([Id])
        SELECT [StepId]
        FROM [Planning].[RoutineItems]
        WHERE [ParentRoutineId] = @Id
          AND [StepId] IS NOT NULL

        UNION

        SELECT [item].[StepId]
        FROM [Planning].[ContainerItems] AS [item]
        INNER JOIN @Containers AS [parent]
            ON [parent].[Id] = [item].[ParentContainerId]
        WHERE [item].[StepId] IS NOT NULL;

        -- Invalidate owners of nested references as well as direct references.
        DECLARE @ReferenceContainers TABLE (Id INT PRIMARY KEY);
        ;WITH Ancestors AS
        (
            SELECT ParentContainerId AS Id FROM [Planning].[ContainerItems] WHERE ReferencedRoutineId=@Id
            UNION ALL
            SELECT [item].ParentContainerId FROM [Planning].[ContainerItems] [item]
            JOIN Ancestors [child] ON [child].Id=[item].ContainerId
        )
        INSERT @ReferenceContainers SELECT DISTINCT Id FROM Ancestors OPTION (MAXRECURSION 32767);
        -- Mark referencing routines as modified before removing their links.
        UPDATE [parent]
        SET [parent].[ModifiedOn] = SYSUTCDATETIME()
        FROM [Planning].[Routines] AS [parent]
        WHERE [parent].[Id] <> @Id
          AND (EXISTS
          (
              SELECT 1
              FROM [Planning].[RoutineItems] AS [reference]
              WHERE [reference].[ParentRoutineId] = [parent].[Id]
                AND [reference].[ReferencedRoutineId] = @Id
          ) OR EXISTS (SELECT 1 FROM [Planning].[RoutineItems] [root]
              JOIN @ReferenceContainers [ancestor] ON [ancestor].Id=[root].ContainerId
              WHERE [root].ParentRoutineId=[parent].Id));

        -- Remove every container-owned row in the deleted tree and every incoming reference.
        DELETE [item]
        FROM [Planning].[ContainerItems] AS [item]
        WHERE [item].[ReferencedRoutineId] = @Id
           OR EXISTS
        (
            SELECT 1
            FROM @Containers AS [owned]
            WHERE [owned].[Id] = [item].[ParentContainerId]
               OR [owned].[Id] = [item].[ContainerId]
        )
           OR EXISTS
        (
            SELECT 1
            FROM @Steps AS [owned]
            WHERE [owned].[Id] = [item].[StepId]
        );

        -- Remove the routine's own rows, incoming references, and any defensive duplicate placements.
        DELETE [item]
        FROM [Planning].[RoutineItems] AS [item]
        WHERE [item].[ParentRoutineId] = @Id
           OR [item].[ReferencedRoutineId] = @Id
           OR EXISTS
        (
            SELECT 1
            FROM @Containers AS [owned]
            WHERE [owned].[Id] = [item].[ContainerId]
        )
           OR EXISTS
        (
            SELECT 1
            FROM @Steps AS [owned]
            WHERE [owned].[Id] = [item].[StepId]
        );

        DELETE FROM [Planning].[GymRoutineItems]
        WHERE [RoutineId] = @Id;

        -- Deleting a routine detaches logs, including locked historical workouts.
        -- Recorded exercises, sets and workout times remain intact.
        UPDATE [Planning].[Workouts] SET [LinkedRoutineId]=NULL,[LinkedRoutineName]=NULL
        WHERE [LinkedRoutineId]=@Id;

        IF EXISTS (SELECT 1 FROM [Planning].[RoutineSchedules] WHERE [RoutineId] = @Id)
            OR EXISTS (SELECT 1 FROM [Planning].[RoutineDateOverrides] WHERE [RoutineId] = @Id)
            UPDATE [Planning].[PlannerSettings] SET [WorkWeekMask] = [WorkWeekMask] WHERE [Id] = 1;
        -- Schedule rules and date exceptions cascade when the routine is deleted.

        DELETE [step]
        FROM [Planning].[Steps] AS [step]
        INNER JOIN @Steps AS [owned]
            ON [owned].[Id] = [step].[Id];

        DELETE [container]
        FROM [Planning].[Containers] AS [container]
        INNER JOIN @Containers AS [owned]
            ON [owned].[Id] = [container].[Id];

        DELETE FROM [Planning].[PlanTimings] WHERE Kind='R' AND Id=@Id;
        DELETE FROM [Planning].[PlanCompletions] WHERE Kind='R' AND Id=@Id;
        DELETE FROM [Planning].[Routines]
        WHERE [Id] = @Id;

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
