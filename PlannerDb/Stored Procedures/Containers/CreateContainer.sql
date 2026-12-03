/*
Purpose:
    Creates new single-owner container content and its initial placement atomically.
Parent rule:
    Supply exactly one of @ParentRoutineId or @ParentContainerId. Gym-owned parents
    are rejected. @Position must be vacant within the selected parent's sequence.
Outputs:
    @Id is Containers.Id (stable content identity). @ItemId is the new placement
    Id from RoutineItems or ContainerItems and is not globally unique across them.
*/
CREATE PROCEDURE [Planning].[CreateContainer]
    @Name NVARCHAR(75),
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

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @OwningRoutineId INT;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @OwningRoutineId OUTPUT;

        INSERT INTO [Planning].[Containers] ([Name])
        VALUES (@Name);

        SET @Id = CONVERT(INT, SCOPE_IDENTITY());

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
                @Id,
                @Position
            );
        END
        ELSE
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
                @Id,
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
