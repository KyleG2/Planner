/*
Purpose:
    Copies step text into a new independently editable step and places it under
    the requested routine/container parent.
Outputs:
    @Id is a new Steps.Id (never the source Id); @ItemId is its placement Id.
*/
CREATE PROCEDURE [Planning].[CopyStep]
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

        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

        DECLARE @Text NVARCHAR(75);
        DECLARE @OwningRoutineId INT;

        SELECT @Text = [Text]
        FROM [Planning].[Steps]
        WHERE [Id] = @SourceId;

        IF @Text IS NULL
        BEGIN
            THROW 51104, 'The requested step was not found.', 1;
        END;

        EXECUTE [PlanningInternal].[AssertGeneralItemParent]
            @ParentRoutineId = @ParentRoutineId,
            @ParentContainerId = @ParentContainerId,
            @OwningRoutineId = @OwningRoutineId OUTPUT;

        INSERT INTO [Planning].[Steps] ([Text])
        VALUES (@Text);

        SET @Id = CONVERT(INT, SCOPE_IDENTITY());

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
