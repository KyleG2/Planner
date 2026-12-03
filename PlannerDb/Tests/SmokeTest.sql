/*
Purpose:
    End-to-end development smoke test for placement, mixed cycle rejection,
    Gym compatibility, deep copying, moving, reordering, and deletion semantics.
Warning:
    This script mutates the current database. Run it only against a disposable
    development/test database, never against a database containing wanted data.
*/
SET NOCOUNT ON;

DECLARE @MorningRoutineId INT;
DECLARE @SkincareRoutineId INT;
DECLARE @GymRoutineId INT;

EXECUTE [Planning].[CreateRoutine]
    @Name = N'Morning plan',
    @TypeCode = N'Regular',
    @Id = @MorningRoutineId OUTPUT;

EXECUTE [Planning].[CreateRoutine]
    @Name = N'Skincare routine',
    @TypeCode = N'Regular',
    @Id = @SkincareRoutineId OUTPUT;

EXECUTE [Planning].[CreateRoutine]
    @Name = N'Gym routine',
    @TypeCode = N'Gym',
    @Id = @GymRoutineId OUTPUT;

DECLARE @MorningContainerId INT;
DECLARE @MorningContainerItemId INT;

EXECUTE [Planning].[CreateContainer]
    @Name = N'Morning',
    @Position = 1,
    @ParentRoutineId = @MorningRoutineId,
    @Id = @MorningContainerId OUTPUT,
    @ItemId = @MorningContainerItemId OUTPUT;

DECLARE @ChildContainerId INT;
DECLARE @ChildContainerItemId INT;

EXECUTE [Planning].[CreateContainer]
    @Name = N'Before breakfast',
    @Position = 1,
    @ParentContainerId = @MorningContainerId,
    @Id = @ChildContainerId OUTPUT,
    @ItemId = @ChildContainerItemId OUTPUT;

DECLARE @StepId INT;
DECLARE @StepItemId INT;

EXECUTE [Planning].[CreateStep]
    @Text = N'Drink water',
    @Position = 1,
    @ParentContainerId = @ChildContainerId,
    @Id = @StepId OUTPUT,
    @ItemId = @StepItemId OUTPUT;

DECLARE @SkincareReferenceItemId INT;

EXECUTE [Planning].[AddRoutineReference]
    @ReferencedRoutineId = @SkincareRoutineId,
    @Position = 2,
    @ParentContainerId = @MorningContainerId,
    @ItemId = @SkincareReferenceItemId OUTPUT;

DECLARE @GymReferenceItemId INT;

EXECUTE [Planning].[AddRoutineReference]
    @ReferencedRoutineId = @GymRoutineId,
    @Position = 2,
    @ParentRoutineId = @MorningRoutineId,
    @ItemId = @GymReferenceItemId OUTPUT;

BEGIN TRY
    DECLARE @InvalidReferenceItemId INT;

    EXECUTE [Planning].[AddRoutineReference]
        @ReferencedRoutineId = @MorningRoutineId,
        @Position = 1,
        @ParentRoutineId = @SkincareRoutineId,
        @ItemId = @InvalidReferenceItemId OUTPUT;

    THROW 52000, 'Expected mixed routine/container cycle rejection.', 1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER() = 52000 OR ERROR_NUMBER() <> 51012
    BEGIN
        THROW;
    END;
END CATCH;

BEGIN TRY
    DECLARE @InvalidGymStepId INT;
    DECLARE @InvalidGymStepItemId INT;

    EXECUTE [Planning].[CreateStep]
        @Text = N'Not allowed',
        @Position = 1,
        @ParentRoutineId = @GymRoutineId,
        @Id = @InvalidGymStepId OUTPUT,
        @ItemId = @InvalidGymStepItemId OUTPUT;

    THROW 52001, 'Expected gym/general-item compatibility rejection.', 1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER() = 52001 OR ERROR_NUMBER() <> 51009
    BEGIN
        THROW;
    END;
END CATCH;

DECLARE @GymItemId INT;

EXECUTE [Planning].[CreateGymRoutineItem]
    @RoutineId = @GymRoutineId,
    @Exercise = N'Squat',
    @Weight = 60.00,
    @Sets = 3,
    @RestAfterSets = 90,
    @Position = 1,
    @Id = @GymItemId OUTPUT;

DECLARE @CopiedStepId INT;
DECLARE @CopiedStepItemId INT;

EXECUTE [Planning].[CopyStep]
    @SourceId = @StepId,
    @Position = 3,
    @ParentContainerId = @MorningContainerId,
    @Id = @CopiedStepId OUTPUT,
    @ItemId = @CopiedStepItemId OUTPUT;

IF @CopiedStepId = @StepId
BEGIN
    THROW 52002, 'CopyStep reused the source step ID.', 1;
END;

DECLARE @CopiedContainerId INT;
DECLARE @CopiedContainerItemId INT;

EXECUTE [Planning].[CopyContainer]
    @SourceId = @ChildContainerId,
    @Position = 3,
    @ParentRoutineId = @MorningRoutineId,
    @Id = @CopiedContainerId OUTPUT,
    @ItemId = @CopiedContainerItemId OUTPUT;

IF @CopiedContainerId = @ChildContainerId
BEGIN
    THROW 52003, 'CopyContainer reused the source container ID.', 1;
END;

DECLARE @MovedContainerItemId INT;

EXECUTE [Planning].[MoveContainer]
    @Id = @CopiedContainerId,
    @Position = 4,
    @ParentContainerId = @MorningContainerId,
    @ItemId = @MovedContainerItemId OUTPUT;

DECLARE @RoutineOrder [Planning].[ItemPositionList];

INSERT INTO @RoutineOrder ([Id], [Position])
VALUES
    (@MorningContainerItemId, 2),
    (@GymReferenceItemId, 1);

EXECUTE [Planning].[ReorderRoutineItems]
    @ParentRoutineId = @MorningRoutineId,
    @Order = @RoutineOrder;

DECLARE @ContainerOrder [Planning].[ItemPositionList];

INSERT INTO @ContainerOrder ([Id], [Position])
VALUES
    (@ChildContainerItemId, 4),
    (@SkincareReferenceItemId, 3),
    (@CopiedStepItemId, 2),
    (@MovedContainerItemId, 1);

EXECUTE [Planning].[ReorderContainerItems]
    @ParentContainerId = @MorningContainerId,
    @Order = @ContainerOrder;

EXECUTE [Planning].[DeleteRoutine]
    @Id = @SkincareRoutineId;

IF EXISTS
(
    SELECT 1
    FROM [Planning].[RoutineItems]
    WHERE [ReferencedRoutineId] = @SkincareRoutineId
)
OR EXISTS
(
    SELECT 1
    FROM [Planning].[ContainerItems]
    WHERE [ReferencedRoutineId] = @SkincareRoutineId
)
BEGIN
    THROW 52004, 'Deleting a routine did not remove all incoming references.', 1;
END;

EXECUTE [Planning].[DeleteRoutine]
    @Id = @MorningRoutineId;

IF EXISTS (SELECT 1 FROM [Planning].[Containers] WHERE [Id] = @MorningContainerId)
BEGIN
    THROW 52005, 'Deleting a routine did not remove an owned container tree.', 1;
END;

IF NOT EXISTS (SELECT 1 FROM [Planning].[Routines] WHERE [Id] = @GymRoutineId)
BEGIN
    THROW 52006, 'Deleting a referring routine deleted the referenced gym routine.', 1;
END;

PRINT N'PlannerDb smoke test passed.';
