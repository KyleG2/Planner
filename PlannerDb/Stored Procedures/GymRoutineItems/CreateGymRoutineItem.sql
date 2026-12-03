/*
Purpose:
    Adds one ordered exercise item to an existing Gym routine.
Compatibility:
    Confirms the routine's stable type code is Gym and defensively rejects a
    routine that already contains general RoutineItems.
Output:
    @Id is the new GymRoutineItems.Id placement/content record.
*/
CREATE PROCEDURE [Planning].[CreateGymRoutineItem]
    @RoutineId INT,
    @Exercise NVARCHAR(150),
    @Weight DECIMAL(8, 2),
    @Sets INT,
    @RestAfterSets INT,
    @Position INT,
    @Id INT OUTPUT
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
            FROM [Planning].[Routines] AS [r]
            INNER JOIN [Planning].[RoutineTypes] AS [rt]
                ON [rt].[Id] = [r].[TypeId]
            WHERE [r].[Id] = @RoutineId
              AND [rt].[Code] = N'Gym'
        )
        BEGIN
            THROW 51112, 'Gym items can be added only to a gym routine.', 1;
        END;

        IF EXISTS
        (
            SELECT 1
            FROM [Planning].[RoutineItems]
            WHERE [ParentRoutineId] = @RoutineId
        )
        BEGIN
            THROW 51113, 'A routine containing general items cannot contain gym items.', 1;
        END;

        DECLARE @ExerciseId INT;
        EXEC [PlanningInternal].[ResolveExercise] @Name=@Exercise, @Id=@ExerciseId OUTPUT;
        INSERT INTO [Planning].[GymRoutineItems]
        (
            [RoutineId],
            [ExerciseId],
            [Weight],
            [Sets],
            [RestAfterSets],
            [Position]
        )
        VALUES
        (
            @RoutineId,
            @ExerciseId,
            @Weight,
            @Sets,
            @RestAfterSets,
            @Position
        );

        SET @Id = CONVERT(INT, SCOPE_IDENTITY());

        UPDATE [Planning].[Routines]
        SET [ModifiedOn] = SYSUTCDATETIME()
        WHERE [Id] = @RoutineId;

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
