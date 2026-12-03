/*
Purpose:
    Removes a routine-reference placement without deleting the referenced routine.
Source identity:
    Supply exactly one of @RoutineItemId or @ContainerItemId. The procedure also
    resolves/touches the root routine whose displayed structure changed.
*/
CREATE PROCEDURE [Planning].[DeleteRoutineReference]
    @RoutineItemId INT = NULL,
    @ContainerItemId INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF (CASE WHEN @RoutineItemId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @ContainerItemId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN
        THROW 51107, 'Specify exactly one routine-item or container-item reference.', 1;
    END;

    BEGIN TRY
        BEGIN TRANSACTION;

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;
        DECLARE @ParentContainerId INT;

        IF @RoutineItemId IS NOT NULL
        BEGIN
            SELECT @OwningRoutineId = [ParentRoutineId]
            FROM [Planning].[RoutineItems]
            WHERE [Id] = @RoutineItemId
              AND [ReferencedRoutineId] IS NOT NULL;

            IF @OwningRoutineId IS NULL
            BEGIN
                THROW 51108, 'The requested routine reference was not found.', 1;
            END;

            DELETE FROM [Planning].[RoutineItems]
            WHERE [Id] = @RoutineItemId;
        END
        ELSE
        BEGIN
            SELECT @ParentContainerId = [ParentContainerId]
            FROM [Planning].[ContainerItems]
            WHERE [Id] = @ContainerItemId
              AND [ReferencedRoutineId] IS NOT NULL;

            IF @ParentContainerId IS NULL
            BEGIN
                THROW 51108, 'The requested routine reference was not found.', 1;
            END;

            EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
                @ContainerId = @ParentContainerId,
                @RoutineId = @OwningRoutineId OUTPUT;

            DELETE FROM [Planning].[ContainerItems]
            WHERE [Id] = @ContainerItemId;
        END;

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
