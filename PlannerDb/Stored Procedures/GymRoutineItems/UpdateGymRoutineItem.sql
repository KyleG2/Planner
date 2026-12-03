/*
Purpose:
    Updates exercise details without changing the item's routine or position.
Side effect:
    Touches the owning routine's ModifiedOn timestamp.
*/
CREATE PROCEDURE [Planning].[UpdateGymRoutineItem]
    @Id INT,
    @Exercise NVARCHAR(150),
    @Weight DECIMAL(8, 2),
    @Sets INT,
    @RestAfterSets INT
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXECUTE [PlanningInternal].[AcquireGraphMutationLock];

    DECLARE @RoutineId INT;

    SELECT @RoutineId = [RoutineId]
    FROM [Planning].[GymRoutineItems]
    WHERE [Id] = @Id;

    IF @RoutineId IS NULL
    BEGIN
        THROW 51114, 'The requested gym routine item was not found.', 1;
    END;

    DECLARE @ExerciseId INT;
    EXEC [PlanningInternal].[ResolveExercise] @Name=@Exercise, @Id=@ExerciseId OUTPUT;
    UPDATE [Planning].[GymRoutineItems]
    SET
        [ExerciseId] = @ExerciseId,
        [Weight] = @Weight,
        [Sets] = @Sets,
        [RestAfterSets] = @RestAfterSets
    WHERE [Id] = @Id;

    UPDATE [Planning].[Routines]
    SET [ModifiedOn] = SYSUTCDATETIME()
    WHERE [Id] = @RoutineId;
    COMMIT TRANSACTION;
    END TRY
    BEGIN CATCH
        IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
        THROW;
    END CATCH;
END;
