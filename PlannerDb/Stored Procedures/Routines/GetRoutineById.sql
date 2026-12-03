/*
Purpose:
    Returns one routine aggregate as four predictable result sets for the DAL:
      1. Routine plus TypeCode.
      2. Top-level RoutineItems with resolved target display fields.
      3. Flat ContainerItems for every owned descendant container.
      4. GymRoutineItems (empty for a normal routine).
Notes:
    ParentContainerId lets the business layer rebuild the container tree. Linked
    routines are described but not recursively loaded; their own details page is
    fetched separately. MAXRECURSION is a safety limit, not cycle prevention.
*/
CREATE PROCEDURE [Planning].[GetRoutineById]
    @Id INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
    BEGIN TRANSACTION;
    EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

    -- Result set 1: routine and stable type code.
    SELECT
        [r].[Id],
        [r].[Name],
        [r].[CreatedOn],
        [r].[ModifiedOn],
        [r].[TypeId],
        [rt].[Code] AS [TypeCode],
        [r].[Version]
    FROM [Planning].[Routines] AS [r]
    INNER JOIN [Planning].[RoutineTypes] AS [rt]
        ON [rt].[Id] = [r].[TypeId]
    WHERE [r].[Id] = @Id;

    -- Result set 2: top-level items for a general routine.
    SELECT
        [ri].[Id],
        [ri].[ParentRoutineId],
        [ri].[ContainerId],
        [c].[Name] AS [ContainerName],
        [ri].[ReferencedRoutineId],
        [rr].[Name] AS [ReferencedRoutineName],
        [rrt].[Code] AS [ReferencedRoutineTypeCode],
        [ri].[StepId],
        [s].[Text] AS [StepText],
        [ri].[Position],
        [rr].[CreatedOn] AS [ReferencedRoutineCreatedOn],
        [rr].[ModifiedOn] AS [ReferencedRoutineModifiedOn]
    FROM [Planning].[RoutineItems] AS [ri]
    LEFT JOIN [Planning].[Containers] AS [c]
        ON [c].[Id] = [ri].[ContainerId]
    LEFT JOIN [Planning].[Routines] AS [rr]
        ON [rr].[Id] = [ri].[ReferencedRoutineId]
    LEFT JOIN [Planning].[RoutineTypes] AS [rrt]
        ON [rrt].[Id] = [rr].[TypeId]
    LEFT JOIN [Planning].[Steps] AS [s]
        ON [s].[Id] = [ri].[StepId]
    WHERE [ri].[ParentRoutineId] = @Id
    ORDER BY [ri].[Position];

    -- Result set 3: every item beneath the routine's owned container tree.
    ;WITH [ContainerTree] AS
    (
        -- get non-null container IDs - base containers
        SELECT [ri].[ContainerId] AS [ContainerId]
        FROM [Planning].[RoutineItems] AS [ri]
        WHERE [ri].[ParentRoutineId] = @Id
          AND [ri].[ContainerId] IS NOT NULL

        UNION ALL --combine rows vertically

        -- all child, grandchild etc. containers
        SELECT [ci].[ContainerId]
        FROM [Planning].[ContainerItems] AS [ci]
        INNER JOIN [ContainerTree] AS [parent]  -- this reference makes it recursive
            ON [parent].[ContainerId] = [ci].[ParentContainerId]
        WHERE [ci].[ContainerId] IS NOT NULL
    )
    SELECT
        [ci].[Id],
        [ci].[ParentContainerId],
        [ci].[ContainerId],
        [c].[Name] AS [ContainerName],
        [ci].[ReferencedRoutineId],
        [rr].[Name] AS [ReferencedRoutineName],
        [rrt].[Code] AS [ReferencedRoutineTypeCode],
        [ci].[StepId],
        [s].[Text] AS [StepText],
        [ci].[Position],
        [rr].[CreatedOn] AS [ReferencedRoutineCreatedOn],
        [rr].[ModifiedOn] AS [ReferencedRoutineModifiedOn]
    FROM [Planning].[ContainerItems] AS [ci]
    INNER JOIN [ContainerTree] AS [tree]  -- only retain containers from the tree
        ON [tree].[ContainerId] = [ci].[ParentContainerId]
    LEFT JOIN [Planning].[Containers] AS [c]
        ON [c].[Id] = [ci].[ContainerId]
    LEFT JOIN [Planning].[Routines] AS [rr]
        ON [rr].[Id] = [ci].[ReferencedRoutineId]
    LEFT JOIN [Planning].[RoutineTypes] AS [rrt]
        ON [rrt].[Id] = [rr].[TypeId]
    LEFT JOIN [Planning].[Steps] AS [s]
        ON [s].[Id] = [ci].[StepId]
    ORDER BY
        [ci].[ParentContainerId],
        [ci].[Position]
    OPTION (MAXRECURSION 32767);

    -- Result set 4: specialised gym items. Empty for non-gym routines.
    SELECT
        [gri].[Id],
        [gri].[RoutineId],
        [exercise].[Name] AS [Exercise],
        [gri].[Weight],
        [gri].[Sets],
        [gri].[RestAfterSets],
        [gri].[Position]
    FROM [Planning].[GymRoutineItems] AS [gri]
    JOIN [Planning].[Exercises] AS [exercise] ON [exercise].[Id] = [gri].[ExerciseId]
    WHERE [gri].[RoutineId] = @Id
    ORDER BY [gri].[Position];
    COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
