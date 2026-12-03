/*
Purpose:
    Validates a proposed parent for a normal RoutineItem/ContainerItem operation.
Parameters:
    Exactly one parent Id is required. @OwningRoutineId returns the root routine,
    resolving upward when the supplied parent is a container.
Compatibility rule:
    Rejects Gym as the owning routine because Gym routines use GymRoutineItems
    rather than the general mixed-item graph.
*/
CREATE PROCEDURE [PlanningInternal].[AssertGeneralItemParent]
    @ParentRoutineId INT = NULL,
    @ParentContainerId INT = NULL,
    @OwningRoutineId INT OUTPUT
AS
BEGIN
    SET NOCOUNT ON;

    SET @OwningRoutineId = NULL;

    IF (CASE WHEN @ParentRoutineId IS NULL THEN 0 ELSE 1 END) +
       (CASE WHEN @ParentContainerId IS NULL THEN 0 ELSE 1 END) <> 1
    BEGIN;
        THROW 51007, 'Specify exactly one parent routine or parent container.', 1;
    END;

    IF @ParentRoutineId IS NOT NULL
    BEGIN
        IF NOT EXISTS
        (
            SELECT 1
            FROM [Planning].[Routines]
            WHERE [Id] = @ParentRoutineId
        )
        BEGIN;
            THROW 51008, 'The parent routine was not found.', 1;
        END;

        SET @OwningRoutineId = @ParentRoutineId;
    END
    ELSE
    BEGIN
        EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
            @ContainerId = @ParentContainerId,
            @RoutineId = @OwningRoutineId OUTPUT;
    END;

    IF EXISTS
    (
        SELECT 1
        FROM [Planning].[Routines] AS [r]
        INNER JOIN [Planning].[RoutineTypes] AS [rt]
            ON [rt].[Id] = [r].[TypeId]
        WHERE [r].[Id] = @OwningRoutineId
          AND [rt].[Code] = N'Gym'
    )
    BEGIN;
        THROW 51009, 'Gym routines can contain only gym routine items.', 1;
    END;
END;
