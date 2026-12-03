/*
Purpose:
    Moves one existing routine-reference placement to a new routine/container.
Source identity:
    Supply exactly one of @RoutineItemId or @ContainerItemId because placement Ids
    are local to their respective tables. The referenced routine itself is not
    moved. The old placement is deleted and @ItemId returns the new placement Id.
Safety:
    Destination compatibility and cycle checks run while the graph lock is held.
*/
CREATE PROCEDURE [Planning].[MoveRoutineReference]
    @Position INT,
    @RoutineItemId INT = NULL,
    @ContainerItemId INT = NULL,
    @ParentRoutineId INT = NULL,
    @ParentContainerId INT = NULL,
    @ItemId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF (CASE WHEN @RoutineItemId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @ContainerItemId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN;
        THROW 51107, 'Specify exactly one routine-item or container-item reference.', 1;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @ReferencedRoutineId INT;
        DECLARE @SourceRoutineId INT;
        DECLARE @DestinationRoutineId INT;
        DECLARE @SourceParentContainerId INT;

        IF @RoutineItemId IS NOT NULL
        BEGIN
            SELECT
                @ReferencedRoutineId = [ReferencedRoutineId],
                @SourceRoutineId = [ParentRoutineId]
            FROM [Planning].[RoutineItems]
            WHERE [Id] = @RoutineItemId
              AND [ReferencedRoutineId] IS NOT NULL;
        END
        ELSE
        BEGIN
            SELECT
                @ReferencedRoutineId = [ReferencedRoutineId],
                @SourceParentContainerId = [ParentContainerId]
            FROM [Planning].[ContainerItems]
            WHERE [Id] = @ContainerItemId
              AND [ReferencedRoutineId] IS NOT NULL;

            -- Find route routine when the routine reference is in a container.
            IF @ReferencedRoutineId IS NOT NULL
            BEGIN
                EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
                    @ContainerId = @SourceParentContainerId,
                    @RoutineId = @SourceRoutineId OUTPUT;
            END;
        END;

        IF @ReferencedRoutineId IS NULL
        BEGIN;
            THROW 51108, 'The requested routine reference was not found.', 1;
        END;

        -- Validates new parent destination
        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @DestinationRoutineId OUTPUT;

        -- Ensure no loop in graph is created
        EXECUTE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @ChildRoutineId = @ReferencedRoutineId;

        IF @RoutineItemId IS NOT NULL
        BEGIN
            DELETE FROM [Planning].[RoutineItems]
            WHERE [Id] = @RoutineItemId;
        END
        ELSE
        BEGIN
            DELETE FROM [Planning].[ContainerItems]
            WHERE [Id] = @ContainerItemId;
        END;

        IF @ParentRoutineId IS NOT NULL
        BEGIN
            INSERT INTO [Planning].[RoutineItems]
            (
                [ParentRoutineId],
                [ReferencedRoutineId],
                [Position]
            )
            VALUES
            (
                @ParentRoutineId,
                @ReferencedRoutineId,
                @Position
            );
        END
        ELSE
        BEGIN
            INSERT INTO [Planning].[ContainerItems]
            (
                [ParentContainerId],
                [ReferencedRoutineId],
                [Position]
            )
            VALUES
            (
                @ParentContainerId,
                @ReferencedRoutineId,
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
