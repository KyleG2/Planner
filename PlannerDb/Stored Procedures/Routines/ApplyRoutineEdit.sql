/*
One editor command, including opening an insertion slot, is one transaction.
The rowversion protects against stale pages; the graph lock protects validation
and writes across routines. Position is a 1-based ordinal in the displayed list.
Existing public procedures remain the primitives for content and ordering.
*/
CREATE PROCEDURE [Planning].[ApplyRoutineEdit]
    @RoutineId INT,
    @Action NVARCHAR(30),
    @ExpectedVersion BINARY(8),
    @Order [Planning].[ItemPositionList] READONLY,
    @ParentContainerId INT = NULL,
    @ItemId INT = NULL,
    @Kind NVARCHAR(20) = NULL,
    @Value NVARCHAR(150) = NULL,
    @Position INT = NULL,
    @SourceId INT = NULL,
    @Weight DECIMAL(8,2) = NULL,
    @Sets INT = NULL,
    @RestAfterSets INT = NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @TypeCode NVARCHAR(50), @CurrentVersion BINARY(8);
        SELECT @TypeCode = [t].[Code], @CurrentVersion = [r].[Version]
        FROM [Planning].[Routines] AS [r]
        JOIN [Planning].[RoutineTypes] AS [t] ON [t].[Id] = [r].[TypeId]
        WHERE [r].[Id] = @RoutineId;
        IF @TypeCode IS NULL
            THROW 51102, 'The routine was not found.', 1;
        IF @ExpectedVersion IS NULL OR @CurrentVersion <> @ExpectedVersion
            THROW 51200, 'The routine has changed. Reload it before editing.', 1;
        IF @Action = N'DeleteRoutine'
        BEGIN
            EXEC [Planning].[DeleteRoutine] @Id=@RoutineId;
            COMMIT TRANSACTION;
            RETURN;
        END;
        IF @Action NOT IN (N'Add', N'Paste', N'RenameRoutine', N'RenameItem', N'UpdateExercise', N'Reorder', N'Remove') OR @Action IS NULL
            THROW 51201, 'Unknown edit action.', 1;

        DECLARE @ParentRoutineId INT = @RoutineId, @Owner INT;
        IF @ParentContainerId IS NOT NULL
        BEGIN
            EXECUTE [PlanningInternal].[ResolveOwningRoutineId]
                @ContainerId = @ParentContainerId, @RoutineId = @Owner OUTPUT;
            IF @Owner <> @RoutineId OR @TypeCode = N'Gym'
                THROW 51007, 'This container does not belong to this routine.', 1;
            SET @ParentRoutineId = NULL;
        END;

        -- Resolve placement IDs only inside the chosen parent. Content IDs from
        -- the browser are never used to rename or remove arbitrary content.
        DECLARE @Siblings TABLE ([Id] INT PRIMARY KEY, [Position] INT, [ContainerId] INT, [StepId] INT, [ReferencedRoutineId] INT);
        IF @TypeCode = N'Gym'
            INSERT @Siblings ([Id], [Position]) SELECT [Id], [Position] FROM [Planning].[GymRoutineItems] WHERE [RoutineId] = @RoutineId;
        ELSE IF @ParentContainerId IS NULL
            INSERT @Siblings SELECT [Id], [Position], [ContainerId], [StepId], [ReferencedRoutineId] FROM [Planning].[RoutineItems] WHERE [ParentRoutineId] = @RoutineId;
        ELSE
            INSERT @Siblings SELECT [Id], [Position], [ContainerId], [StepId], [ReferencedRoutineId] FROM [Planning].[ContainerItems] WHERE [ParentContainerId] = @ParentContainerId;

        DECLARE @ContainerId INT, @StepId INT, @ReferenceId INT, @NewId INT, @NewItemId INT;
        IF @Action IN (N'RenameItem', N'UpdateExercise', N'Remove')
        BEGIN
            IF @ItemId IS NULL OR NOT EXISTS (SELECT 1 FROM @Siblings WHERE [Id] = @ItemId)
                THROW 51108, 'The item was not found in this parent.', 1;
            SELECT @ContainerId = [ContainerId], @StepId = [StepId], @ReferenceId = [ReferencedRoutineId] FROM @Siblings WHERE [Id] = @ItemId;
        END;

        IF @Action = N'RenameRoutine'
        BEGIN
            IF @Value IS NULL OR LEN(LTRIM(RTRIM(@Value))) = 0
                THROW 51201, 'Enter a routine name.', 1;
            EXECUTE [Planning].[UpdateRoutine] @Id = @RoutineId, @Name = @Value;
        END
        ELSE IF @Action = N'RenameItem'
        BEGIN
            IF @Value IS NULL OR LEN(LTRIM(RTRIM(@Value))) = 0 OR DATALENGTH(@Value) > 150
                THROW 51201, 'Enter between 1 and 75 characters.', 1;
            IF @ContainerId IS NOT NULL
                EXECUTE [Planning].[UpdateContainer] @Id = @ContainerId, @Name = @Value;
            ELSE IF @StepId IS NOT NULL
                EXECUTE [Planning].[UpdateStep] @Id = @StepId, @Text = @Value;
            ELSE
                THROW 51201, 'Open the linked routine to rename it.', 1;
        END
        ELSE IF @Action = N'UpdateExercise'
        BEGIN
            IF @TypeCode <> N'Gym' THROW 51201, 'This is not a gym routine.', 1;
            EXECUTE [Planning].[UpdateGymRoutineItem] @Id = @ItemId, @Exercise = @Value, @Weight = @Weight, @Sets = @Sets, @RestAfterSets = @RestAfterSets;
        END
        ELSE IF @Action = N'Remove'
        BEGIN
            IF @TypeCode = N'Gym'
                EXECUTE [Planning].[DeleteGymRoutineItem] @Id = @ItemId;
            ELSE IF @ContainerId IS NOT NULL
                EXECUTE [Planning].[DeleteContainer] @Id = @ContainerId;
            ELSE IF @StepId IS NOT NULL
                EXECUTE [Planning].[DeleteStep] @Id = @StepId;
            ELSE IF @ParentContainerId IS NULL
                EXECUTE [Planning].[DeleteRoutineReference] @RoutineItemId = @ItemId;
            ELSE
                EXECUTE [Planning].[DeleteRoutineReference] @ContainerItemId = @ItemId;
        END
        ELSE IF @Action IN (N'Add', N'Paste')
        BEGIN
            IF @Position IS NULL OR @Position < 1 OR @Position > (SELECT COUNT(*) + 1 FROM @Siblings)
                THROW 51109, 'The insertion position is invalid.', 1;
            IF @Kind IS NULL OR @Kind NOT IN (N'Step', N'Container', N'Routine', N'Exercise')
                THROW 51201, 'Choose an item type.', 1;
            IF (@TypeCode = N'Gym' AND @Kind <> N'Exercise') OR (@TypeCode <> N'Gym' AND @Kind = N'Exercise')
                THROW 51201, 'This item type is incompatible with the routine.', 1;
            IF @Action = N'Add' AND @Kind IN (N'Step', N'Container') AND
                (@Value IS NULL OR LEN(LTRIM(RTRIM(@Value))) = 0 OR DATALENGTH(@Value) > 150)
                THROW 51201, 'Enter between 1 and 75 characters.', 1;

            -- Compact any legacy gaps, leaving one vacant position. Reordering
            -- and creation roll back together if a duplicate/cycle is rejected.
            DECLARE @InsertionOrder [Planning].[ItemPositionList];
            INSERT @InsertionOrder ([Id], [Position])
            SELECT [Id], [Ordinal] + CASE WHEN [Ordinal] >= @Position THEN 1 ELSE 0 END
            FROM (SELECT [Id], ROW_NUMBER() OVER (ORDER BY [Position], [Id]) AS [Ordinal] FROM @Siblings) AS [ranked];
            IF @TypeCode = N'Gym'
                EXECUTE [Planning].[ReorderGymRoutineItems] @RoutineId = @RoutineId, @Order = @InsertionOrder;
            ELSE IF @ParentContainerId IS NULL
                EXECUTE [Planning].[ReorderRoutineItems] @ParentRoutineId = @RoutineId, @Order = @InsertionOrder;
            ELSE
                EXECUTE [Planning].[ReorderContainerItems] @ParentContainerId = @ParentContainerId, @Order = @InsertionOrder;

            IF @Kind = N'Routine'
                EXECUTE [Planning].[AddRoutineReference] @ReferencedRoutineId = @SourceId, @Position = @Position, @ParentRoutineId = @ParentRoutineId, @ParentContainerId = @ParentContainerId, @ItemId = @NewItemId OUTPUT;
            ELSE IF @Kind = N'Step' AND @Action = N'Add'
                EXECUTE [Planning].[CreateStep] @Text = @Value, @Position = @Position, @ParentRoutineId = @ParentRoutineId, @ParentContainerId = @ParentContainerId, @Id = @NewId OUTPUT, @ItemId = @NewItemId OUTPUT;
            ELSE IF @Kind = N'Container' AND @Action = N'Add'
                EXECUTE [Planning].[CreateContainer] @Name = @Value, @Position = @Position, @ParentRoutineId = @ParentRoutineId, @ParentContainerId = @ParentContainerId, @Id = @NewId OUTPUT, @ItemId = @NewItemId OUTPUT;
            ELSE IF @Kind = N'Step'
                EXECUTE [Planning].[CopyStep] @SourceId = @SourceId, @Position = @Position, @ParentRoutineId = @ParentRoutineId, @ParentContainerId = @ParentContainerId, @Id = @NewId OUTPUT, @ItemId = @NewItemId OUTPUT;
            ELSE IF @Kind = N'Container'
                EXECUTE [Planning].[CopyContainer] @SourceId = @SourceId, @Position = @Position, @ParentRoutineId = @ParentRoutineId, @ParentContainerId = @ParentContainerId, @Id = @NewId OUTPUT, @ItemId = @NewItemId OUTPUT;
            ELSE
            BEGIN
                IF @Action = N'Paste'
                BEGIN
                    IF NOT EXISTS (SELECT 1 FROM [Planning].[GymRoutineItems] WHERE [Id] = @SourceId)
                        THROW 51114, 'The copied exercise was not found.', 1;
                    SELECT @Value = [e].[Name], @Weight = [g].[Weight], @Sets = [g].[Sets], @RestAfterSets = [g].[RestAfterSets]
                    FROM [Planning].[GymRoutineItems] [g] JOIN [Planning].[Exercises] [e] ON [e].[Id]=[g].[ExerciseId] WHERE [g].[Id] = @SourceId;
                END;
                EXECUTE [Planning].[CreateGymRoutineItem] @RoutineId = @RoutineId, @Exercise = @Value, @Weight = @Weight, @Sets = @Sets, @RestAfterSets = @RestAfterSets, @Position = @Position, @Id = @NewId OUTPUT;
            END;
        END
        ELSE IF @Action = N'Reorder'
        BEGIN
            IF @TypeCode = N'Gym'
                EXECUTE [Planning].[ReorderGymRoutineItems] @RoutineId = @RoutineId, @Order = @Order;
            ELSE IF @ParentContainerId IS NULL
                EXECUTE [Planning].[ReorderRoutineItems] @ParentRoutineId = @RoutineId, @Order = @Order;
            ELSE
                EXECUTE [Planning].[ReorderContainerItems] @ParentContainerId = @ParentContainerId, @Order = @Order;
        END;

        COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
