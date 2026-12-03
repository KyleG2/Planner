/*
Purpose:
    Deep-copies a container subtree into a new routine/container placement.
Copy semantics:
    Every container and step receives a new content Id. Routine references remain
    links to the existing routines rather than cloning those routines.
Implementation:
    @ContainerMap pairs source and new container Ids while copying top-down. Steps
    and references are then recreated under the mapped parents. Each recreated
    routine edge is cycle-checked before insertion.
Outputs:
    @Id is the copied root Containers.Id; @ItemId is its new placement Id.
*/
CREATE PROCEDURE [Planning].[CopyContainer]
    @SourceId INT,
    @Position INT,
    @ParentRoutineId INT = NULL,
    @ParentContainerId INT = NULL,
    @Id INT OUTPUT,
    @ItemId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    BEGIN TRY
        BEGIN TRANSACTION;

        -- Keep the graph unchanged while the full copy is assembled.
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        -- Validate the source and the requested destination parent.
        IF NOT EXISTS
        (
            SELECT 1
            FROM [Planning].[Containers]
            WHERE [Id] = @SourceId
        )
        BEGIN;
            THROW 51103, 'The requested container was not found.', 1;
        END;

        -- This is for the base DestinationRoutineId so that modifiedOn can be updated
        DECLARE @DestinationRoutineId INT;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @DestinationRoutineId OUTPUT;

        -- Validate before reading/copying the source incrementally. In particular,
        -- inserting into its own subtree would make the copy discover itself.
        EXECUTE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @ChildContainerId = @SourceId;

        -- Maps each original container to its newly created copy.
        DECLARE @ContainerMap TABLE
        (
            [SourceId] INT NOT NULL PRIMARY KEY, -- original root container
            [NewId] INT NULL,                    -- not copied yet
            [SourceParentId] INT NULL,           -- no parent within the copied subtree
            [Position] INT NULL                  -- no original position needed
        );

        -- Seed the work list with the ROOT container being copied.
        INSERT INTO @ContainerMap
        (
            [SourceId],
            [SourceParentId],
            [Position]
        )
        VALUES
        (
            @SourceId,
            NULL,
            NULL
        );

        DECLARE @CurrentSourceId INT;
        DECLARE @CurrentSourceParentId INT;
        DECLARE @CurrentPosition INT;
        DECLARE @NewContainerId INT;
        DECLARE @NewParentContainerId INT;
        DECLARE @ContainerName NVARCHAR(75);

        -- Copy every container top-down so each copied parent exists before its children.
        WHILE EXISTS
        (
            SELECT 1
            FROM @ContainerMap
            WHERE [NewId] IS NULL
        )
        BEGIN
            -- Take the next source container that has not yet been copied.
            SELECT TOP (1)
                @CurrentSourceId = [SourceId],
                @CurrentSourceParentId = [SourceParentId],
                @CurrentPosition = [Position]
            FROM @ContainerMap
            WHERE [NewId] IS NULL
            ORDER BY [SourceId];

            SELECT @ContainerName = [Name]
            FROM [Planning].[Containers]
            WHERE [Id] = @CurrentSourceId;

            --Copy the Container name into the containers - an Id will be auto generated
            INSERT INTO [Planning].[Containers] ([Name])
            VALUES (@ContainerName);

            SET @NewContainerId = CONVERT(INT, SCOPE_IDENTITY());

            -- Remember the new Id for later child, step, and reference placement.
            UPDATE @ContainerMap
            SET [NewId] = @NewContainerId
            WHERE [SourceId] = @CurrentSourceId;

            -- Place the copied ROOT at the requested destination.
            IF @CurrentSourceParentId IS NULL
            BEGIN
                SET @Id = @NewContainerId;

                -- if there is a parent routine, insert into routine items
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
                        @NewContainerId,
                        @Position
                    );
                END
                ELSE
                -- if there is a parent container, insert into container items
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
                        @NewContainerId,
                        @Position
                    );
                END;

                SET @ItemId = CONVERT(INT, SCOPE_IDENTITY());
            END
            ELSE
            BEGIN
                -- Place a copied child beneath the copied version of its parent. 
                -- Only runs if current source parent id is not null!
                SELECT @NewParentContainerId = [NewId]
                FROM @ContainerMap
                WHERE [SourceId] = @CurrentSourceParentId;

                INSERT INTO [Planning].[ContainerItems]
                (
                    [ParentContainerId],
                    [ContainerId],
                    [Position]
                )
                VALUES
                (
                    @NewParentContainerId,
                    @NewContainerId,
                    @CurrentPosition
                );
            END;

            -- Add this source container's child containers to the work list.
            -- Runs for ROOT and children
            INSERT INTO @ContainerMap
            (
                [SourceId],
                [SourceParentId],
                [Position]
            )
            SELECT
                [child].[ContainerId],
                @CurrentSourceId,
                [child].[Position]
            FROM [Planning].[ContainerItems] AS [child]
            WHERE [child].[ParentContainerId] = @CurrentSourceId
              AND [child].[ContainerId] IS NOT NULL
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM @ContainerMap AS [known]
                  WHERE [known].[SourceId] = [child].[ContainerId]
              );
        END;

        -- Collect every source step together with its copied parent container Id.
        DECLARE @StepCopies TABLE
        (
            [RowId] INT IDENTITY(1, 1) NOT NULL PRIMARY KEY,
            [NewParentContainerId] INT NOT NULL,
            [SourceStepId] INT NOT NULL,
            [Position] INT NOT NULL
        );

        INSERT INTO @StepCopies
        (
            [NewParentContainerId],
            [SourceStepId],
            [Position]
        )
        SELECT
            [map].[NewId],
            [item].[StepId],
            [item].[Position]
        FROM @ContainerMap AS [map]
        INNER JOIN [Planning].[ContainerItems] AS [item]
            ON [item].[ParentContainerId] = [map].[SourceId]
        WHERE [item].[StepId] IS NOT NULL;

        DECLARE @CopyRowId INT;
        DECLARE @SourceStepId INT;
        DECLARE @StepText NVARCHAR(75);
        DECLARE @NewStepId INT;

        -- Copy each step as new content, preserving its position.
        WHILE EXISTS (SELECT 1 FROM @StepCopies)
        BEGIN
            SELECT TOP (1)
                @CopyRowId = [RowId],
                @NewParentContainerId = [NewParentContainerId],
                @SourceStepId = [SourceStepId],
                @CurrentPosition = [Position]
            FROM @StepCopies
            ORDER BY [RowId];

            SELECT @StepText = [Text]
            FROM [Planning].[Steps]
            WHERE [Id] = @SourceStepId;

            INSERT INTO [Planning].[Steps] ([Text])
            VALUES (@StepText);

            SET @NewStepId = CONVERT(INT, SCOPE_IDENTITY());

            INSERT INTO [Planning].[ContainerItems]
            (
                [ParentContainerId],
                [StepId],
                [Position]
            )
            VALUES
            (
                @NewParentContainerId,
                @NewStepId,
                @CurrentPosition
            );

            DELETE FROM @StepCopies
            WHERE [RowId] = @CopyRowId;
        END;

        -- Collect routine links; their target routines are referenced, not copied.
        DECLARE @RoutineReferenceCopies TABLE
        (
            [RowId] INT IDENTITY(1, 1) NOT NULL PRIMARY KEY,
            [NewParentContainerId] INT NOT NULL,
            [ReferencedRoutineId] INT NOT NULL,
            [Position] INT NOT NULL
        );

        INSERT INTO @RoutineReferenceCopies
        (
            [NewParentContainerId],
            [ReferencedRoutineId],
            [Position]
        )
        SELECT
            [map].[NewId],
            [item].[ReferencedRoutineId],
            [item].[Position]
        FROM @ContainerMap AS [map]
        INNER JOIN [Planning].[ContainerItems] AS [item]
            ON [item].[ParentContainerId] = [map].[SourceId]
        WHERE [item].[ReferencedRoutineId] IS NOT NULL;

        DECLARE @ReferencedRoutineId INT;

        -- Recreate each routine link beneath the corresponding copied container.
        WHILE EXISTS (SELECT 1 FROM @RoutineReferenceCopies)
        BEGIN
            SELECT TOP (1)
                @CopyRowId = [RowId],
                @NewParentContainerId = [NewParentContainerId],
                @ReferencedRoutineId = [ReferencedRoutineId],
                @CurrentPosition = [Position]
            FROM @RoutineReferenceCopies
            ORDER BY [RowId];

            -- The new destination can change reachability, so validate every link again.
            EXECUTE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
                @ParentContainerId = @NewParentContainerId,
                @ChildRoutineId = @ReferencedRoutineId;

            INSERT INTO [Planning].[ContainerItems]
            (
                [ParentContainerId],
                [ReferencedRoutineId],
                [Position]
            )
            VALUES
            (
                @NewParentContainerId,
                @ReferencedRoutineId,
                @CurrentPosition
            );

            DELETE FROM @RoutineReferenceCopies
            WHERE [RowId] = @CopyRowId;
        END;

        -- Record the aggregate change on the destination routine.
        UPDATE [Planning].[Routines]
        SET [ModifiedOn] = SYSUTCDATETIME()
        WHERE [Id] = @DestinationRoutineId;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0
        BEGIN
            -- Remove every partial copy if any validation or insert failed.
            ROLLBACK TRANSACTION;
        END;

        THROW;
    END CATCH;
END;
