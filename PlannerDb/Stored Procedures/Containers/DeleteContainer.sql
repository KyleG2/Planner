/*
Purpose:
    Deletes a container and its complete owned subtree.
Deletion semantics:
    Descendant containers and steps are collected and deleted. Routine-reference
    placement rows inside the subtree are deleted, but the referenced routines
    remain. The root owning routine is touched after the structural change.
Implementation:
    Procedure-scoped @Containers/@Steps tables hold the deletion set so FK-facing
    placement rows can be removed before their content records.
*/
CREATE PROCEDURE [Planning].[DeleteContainer]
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
            FROM [Planning].[Containers]
            WHERE [Id] = @Id
        )
        BEGIN;
            THROW 51103, 'The requested container was not found.', 1;
        END;

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @ContainerId = @Id,
            @RoutineId = @OwningRoutineId OUTPUT;

        -- All containers to be deleted
        DECLARE @Containers TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        DECLARE @Steps TABLE
        (
            [Id] INT NOT NULL PRIMARY KEY
        );

        INSERT INTO @Containers ([Id])
        VALUES (@Id);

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
        SELECT DISTINCT [item].[StepId]
        FROM [Planning].[ContainerItems] AS [item]
        INNER JOIN @Containers AS [parent]
            ON [parent].[Id] = [item].[ParentContainerId]
        WHERE [item].[StepId] IS NOT NULL;

        -- Remove owned placements and routine references. Referenced routines remain.
        DELETE [item]
        FROM [Planning].[ContainerItems] AS [item]
        WHERE EXISTS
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

        DELETE [item]
        FROM [Planning].[RoutineItems] AS [item]
        WHERE EXISTS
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

        -- Delete from content tables (not placement)
        DELETE [step]
        FROM [Planning].[Steps] AS [step]
        INNER JOIN @Steps AS [owned]
            ON [owned].[Id] = [step].[Id];

        DELETE [container]
        FROM [Planning].[Containers] AS [container]
        INNER JOIN @Containers AS [owned]
            ON [owned].[Id] = [container].[Id];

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
