-- Fixed session-context command, kept dynamic like AcquireGraphMutationLock so SSDT does not
-- require a machine-specific master.dacpac. Only typed GUID/bit literals are concatenated.
CREATE PROCEDURE [PlanningInternal].[SetDemoContext] @Owner UNIQUEIDENTIFIER=NULL,@Cleanup BIT=NULL
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @Command NVARCHAR(500)=N'EXEC sys.sp_set_session_context @key=N''PlannerOwnerId'',@value='
        +CASE WHEN @Owner IS NULL THEN N'NULL' ELSE N'N'''+CONVERT(NVARCHAR(36),@Owner)+N'''' END
        +N'; EXEC sys.sp_set_session_context @key=N''PlannerDemoCleanup'',@value='
        +CASE WHEN @Cleanup IS NULL THEN N'NULL' ELSE CONVERT(NVARCHAR(1),@Cleanup) END+N';';
    EXEC(@Command);
END;
