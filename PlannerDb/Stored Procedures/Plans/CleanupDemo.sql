-- Deletes at most one expired/ended visitor planner per transaction. Metadata is a non-personal
-- tombstone used by RLS to block delayed writes, even after all planner content has been removed.
CREATE PROCEDURE [Planning].[CleanupDemo]
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF (DB_NAME() NOT LIKE N'%[_]Demo' AND DB_NAME() NOT LIKE N'%[_]DemoTest') RETURN;
    DECLARE @Owner UNIQUEIDENTIFIER,@Id UNIQUEIDENTIFIER,@Now DATETIME2(3)=SYSUTCDATETIME();
    DECLARE @Prior UNIQUEIDENTIFIER=TRY_CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId')),
        @PriorCleanup BIT=TRY_CONVERT(BIT,SESSION_CONTEXT(N'PlannerDemoCleanup'));
    BEGIN TRY
        BEGIN TRANSACTION;
        EXEC [PlanningInternal].[AcquireGraphMutationLock];
        SELECT TOP(1) @Id=Id,@Owner=OwnerId FROM [PlanningInternal].[DemoSessions] WITH(UPDLOCK,READPAST,READCOMMITTEDLOCK)
            WHERE State='Ended' OR (State='Active' AND (ExpiresAtUtc<=@Now OR DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)<=@Now))
            ORDER BY ExpiresAtUtc;
        IF @Id IS NULL BEGIN COMMIT; SELECT 0 AS Purged; RETURN; END;
        EXEC [PlanningInternal].[PurgeDemoOwner] @Id=@Id;
        COMMIT;
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
        SELECT 1 AS Purged;
    END TRY
    BEGIN CATCH
        IF @@TRANCOUNT>0 ROLLBACK;
        EXEC [PlanningInternal].[SetDemoContext] @Owner=@Prior,@Cleanup=@PriorCleanup;
        THROW;
    END CATCH;
END;
