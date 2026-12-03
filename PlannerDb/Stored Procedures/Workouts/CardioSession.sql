-- PlannerDb/Stored Procedures/Workouts/CardioSession.sql
-- CardioRepository command boundary for get/create/save/delete. Creation tokens prevent duplicate
-- starts; rowversion and the server edit deadline protect updates, while deletion remains a
-- separate action.

CREATE PROCEDURE [Planning].[CardioSession]
    @Action NVARCHAR(10), @Id INT=NULL, @CreationToken UNIQUEIDENTIFIER=NULL,
    @Activity NVARCHAR(75)=NULL,@Title NVARCHAR(150)=NULL,@TimeZoneId NVARCHAR(100)=NULL,@LocalDate DATE=NULL,
    @StartedAtUtc DATETIME2(3)=NULL,@DurationSeconds INT=NULL,@DistanceKm DECIMAL(9,3)=NULL,@Notes NVARCHAR(500)=NULL,@ExpectedVersion BINARY(8)=NULL
AS
BEGIN
    SET NOCOUNT ON; SET XACT_ABORT ON;
    IF @Action NOT IN ('Get','Create','Save','Delete') THROW 51500,'Choose a valid cardio action.',1;
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        IF @Action='Create'
        BEGIN
            IF @CreationToken IS NULL OR @Activity IS NULL OR @TimeZoneId IS NULL OR @LocalDate IS NULL THROW 51500,'Choose a cardio activity.',1;
            SELECT @Id=Id FROM [Planning].[CardioSessions] WHERE CreationToken=@CreationToken;
            IF @Id IS NULL
            BEGIN
                INSERT [Planning].[CardioSessions](CreationToken,Activity,Title,TimeZoneId,LocalDate,StartedAtUtc)
                VALUES(@CreationToken,@Activity,@Activity,@TimeZoneId,@LocalDate,SYSUTCDATETIME());
                SET @Id=SCOPE_IDENTITY();
            END;
        END;
        IF NOT EXISTS(SELECT 1 FROM [Planning].[CardioSessions] WHERE Id=@Id) THROW 51503,'This cardio session was not found.',1;
        IF @Action IN ('Save','Delete') AND NOT EXISTS(SELECT 1 FROM [Planning].[CardioSessions] WHERE Id=@Id AND Version=@ExpectedVersion)
            THROW 51501,'This session changed in another window. Reload before saving.',1;
        IF @Action='Save'
        BEGIN
            IF EXISTS(SELECT 1 FROM [Planning].[CardioSessions] WHERE Id=@Id AND DATEADD(DAY,1,CreatedOnUtc)<=SYSUTCDATETIME())
                THROW 51502,'This session is read-only after 24 hours.',1;
            IF @Activity IS NULL OR @Title IS NULL OR @StartedAtUtc IS NULL OR @StartedAtUtc>DATEADD(MINUTE,5,SYSUTCDATETIME())
                THROW 51500,'Enter an activity, title and valid start time.',1;
            UPDATE [Planning].[CardioSessions] SET Activity=@Activity,Title=@Title,StartedAtUtc=@StartedAtUtc,
                DurationSeconds=@DurationSeconds,DistanceKm=@DistanceKm,Notes=@Notes WHERE Id=@Id;
        END;
        IF @Action='Delete' DELETE [Planning].[CardioSessions] WHERE Id=@Id;
        ELSE SELECT *,DATEADD(DAY,1,CreatedOnUtc) AS LocksAtUtc,SYSUTCDATETIME() AS ServerNowUtc FROM [Planning].[CardioSessions] WHERE Id=@Id;
        COMMIT;
    END TRY BEGIN CATCH IF XACT_STATE()<>0 ROLLBACK; THROW; END CATCH;
END;
