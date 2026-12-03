/*
Purpose:
    Adds a reusable link to an existing routine under a routine or container.
Ownership:
    The referenced routine is not copied or owned by this placement. Removing the
    item later removes only the link. The enclosing root routine must not be Gym.
Safety:
    The referenced routine and parent are validated, then mixed routine/container
    reachability is checked under the graph lock before the edge is inserted.
Output:
    @ItemId is the new RoutineItems.Id or ContainerItems.Id placement.
*/
CREATE PROCEDURE [Planning].[AddRoutineReference]
    @ReferencedRoutineId INT,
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
            FROM [Planning].[Routines]
            WHERE [Id] = @ReferencedRoutineId
        )
        BEGIN
            THROW 51102, 'The referenced routine was not found.', 1;
        END;

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @OwningRoutineId OUTPUT;

        EXECUTE [PlanningInternal].[AssertPlacementDoesNotCreateCycle]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @ChildRoutineId = @ReferencedRoutineId;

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
