-- Public capability endpoint: accepts a random form intent, never a caller-chosen owner. Both the
-- database name and application feature flag must explicitly opt in to public demos.
CREATE PROCEDURE [Planning].[StartDemo]
    @CreationToken UNIQUEIDENTIFIER, @Today DATE, @TimeZoneId NVARCHAR(100), @SampleJson NVARCHAR(MAX),
    @IdleMinutes INT=30, @LifetimeMinutes INT=120, @MaximumSessions INT=20,
    @PreviousId UNIQUEIDENTIFIER=NULL,@PreviousOwnerId UNIQUEIDENTIFIER=NULL
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF (DB_NAME() NOT LIKE N'%[_]Demo' AND DB_NAME() NOT LIKE N'%[_]DemoTest')
        THROW 51050,'Demo access requires a dedicated demo database.',1;
    IF @CreationToken IS NULL OR @CreationToken='00000000-0000-0000-0000-000000000000'
       OR @IdleMinutes NOT BETWEEN 1 AND 120 OR @LifetimeMinutes NOT BETWEEN 1 AND 120
       OR @MaximumSessions NOT BETWEEN 1 AND 100 OR @Today IS NULL
       OR ABS(DATEDIFF(DAY,@Today,CONVERT(DATE,SYSUTCDATETIME())))>1
       OR @TimeZoneId IS NULL OR LEN(@TimeZoneId)=0
       OR ISJSON(@SampleJson,OBJECT)<>1 OR DATALENGTH(@SampleJson)>250000
       OR (@PreviousId IS NULL AND @PreviousOwnerId IS NOT NULL) OR (@PreviousId IS NOT NULL AND @PreviousOwnerId IS NULL)
        THROW 51000,'Invalid demo settings.',1;
    IF JSON_VALUE(@SampleJson,'$.version') IS NULL OR JSON_VALUE(@SampleJson,'$.version')<>'popular-v2'
        OR TRY_CONVERT(DATE,JSON_VALUE(@SampleJson,'$.today')) IS NULL OR TRY_CONVERT(DATE,JSON_VALUE(@SampleJson,'$.today'))<>@Today
        OR JSON_VALUE(@SampleJson,'$.timeZoneId') IS NULL OR JSON_VALUE(@SampleJson,'$.timeZoneId')<>@TimeZoneId
        THROW 51000,'Invalid demo sample manifest.',1;
    DECLARE @Now DATETIME2(3)=SYSUTCDATETIME(),@Owner UNIQUEIDENTIFIER,@Id UNIQUEIDENTIFIER;
    DECLARE @Prior UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
        @PriorCleanup BIT=TRY_CONVERT(BIT,SESSION_CONTEXT(N'PlannerDemoCleanup'));
    BEGIN TRY
        BEGIN TRANSACTION;
        -- Serialises retries and the global capacity check across API processes.
        EXEC(N'DECLARE @r INT; EXEC @r=sys.sp_getapplock @Resource=N''Planning.DemoProvision'',@LockMode=N''Exclusive'',@LockOwner=N''Transaction'',@LockTimeout=10000; IF @r<0 THROW 51050,''The demo is busy. Try again shortly.'',1;');
        -- Match cleanup's graph-before-session-row lock order, including during atomic restart.
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        SET @Now=SYSUTCDATETIME();
        SELECT @Id=Id,@Owner=OwnerId FROM [PlanningInternal].[DemoSessions] WHERE CreationToken=@CreationToken;
        IF @Id IS NOT NULL AND NOT EXISTS(SELECT 1 FROM [PlanningInternal].[DemoSessions] WHERE Id=@Id AND State='Active' AND ExpiresAtUtc>@Now AND DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)>@Now)
            THROW 51051,'This demo has ended. Start a new demo.',1;
        IF @Id IS NULL
        BEGIN
            -- A replacement is seeded before the previous session is revoked. Both operations
            -- commit together; failed provisioning leaves the previous planner available.
            IF @PreviousId IS NOT NULL AND NOT EXISTS(SELECT 1 FROM [PlanningInternal].[DemoSessions]
                WHERE Id=@PreviousId AND OwnerId=@PreviousOwnerId AND State='Active' AND ExpiresAtUtc>@Now
                    AND DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)>@Now)
                THROW 51051,'This demo has ended. Start a new demo.',1;
            -- Count all unpurged sessions, including expired ones, so failed cleanup cannot permit
            -- unbounded planner-data growth. Cleanup frees capacity without manual intervention.
            IF (SELECT COUNT(*) FROM [PlanningInternal].[DemoSessions] WHERE State<>'Purged' AND (@PreviousId IS NULL OR Id<>@PreviousId))>=@MaximumSessions
                THROW 51050,'The demo is busy. Try again shortly.',1;
            SET @Id=NEWID(); SET @Owner=NEWID();
            INSERT [PlanningInternal].[DemoSessions](Id,OwnerId,CreationToken,StartedAtUtc,LastActiveAtUtc,ExpiresAtUtc,IdleMinutes,State,SeedVersion)
                VALUES(@Id,@Owner,@CreationToken,@Now,@Now,DATEADD(MINUTE,@LifetimeMinutes,@Now),@IdleMinutes,'Active','popular-v2');
            EXEC [PlanningInternal].[SetDemoContext] @Owner=@Owner;
            EXEC [PlanningInternal].[SeedDemoOwner] @Today,@TimeZoneId,@SampleJson;
            IF @PreviousId IS NOT NULL UPDATE [PlanningInternal].[DemoSessions] SET State='Ended' WHERE Id=@PreviousId AND OwnerId=@PreviousOwnerId AND State='Active';
            IF @PreviousId IS NOT NULL EXEC [PlanningInternal].[PurgeDemoOwner] @Id=@PreviousId;
        END;
        COMMIT;
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
        SELECT Id,OwnerId,StartedAtUtc,LastActiveAtUtc,ExpiresAtUtc,IdleMinutes,SeedVersion
            FROM [PlanningInternal].[DemoSessions] WHERE Id=@Id;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
        THROW;
    END CATCH;
END;
