/*
Purpose:
    Creates new single-owner step content and its initial placement atomically.
Parent rule:
    Supply exactly one routine/container parent. Gym-owned parents are rejected,
    and @Position must be vacant in the selected parent's mixed item sequence.
Outputs:
    @Id is Steps.Id; @ItemId is the RoutineItems/ContainerItems placement Id.
*/
CREATE PROCEDURE [Planning].[CreateStep]
    @Text NVARCHAR(75),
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

        -- Create actual step
        INSERT INTO [Planning].[Steps] ([Text])
        VALUES (@Text);

        SET @Id = CONVERT(INT, SCOPE_IDENTITY());

        -- Create step position in owning routine or container
        IF @ParentRoutineId IS NOT NULL
        BEGIN
            INSERT INTO [Planning].[RoutineItems]
            (
                [ParentRoutineId],
                [StepId],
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
                [StepId],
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
