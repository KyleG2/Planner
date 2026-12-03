/* Administrator-only operation. This schema is not executable by PlannerApplication. */
CREATE PROCEDURE [PlanningInternal].[ProvisionOwner]
    @OwnerId UNIQUEIDENTIFIER,
    @ClaimExisting BIT = 0
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;
    IF @OwnerId IS NULL OR @OwnerId='00000000-0000-0000-0000-000000000000'
        THROW 51000, 'A valid owner is required.', 1;
    IF (@ClaimExisting=1 AND @OwnerId<>'00000000-0000-0000-0000-000000000001')
       OR (@ClaimExisting=0 AND @OwnerId='00000000-0000-0000-0000-000000000001')
        THROW 51000, 'The initial owner must explicitly claim existing records.', 1;
    BEGIN TRANSACTION;
    -- The only interpolated value has already been typed as a GUID. This keeps
    -- the SQL project independent of a machine-specific master.dacpac reference.
    DECLARE @SetOwner NVARCHAR(250)=N'EXEC sys.sp_set_session_context @key=N''PlannerOwnerId'',@value=N'''+CONVERT(NVARCHAR(36),@OwnerId)+N''';';
    EXECUTE(@SetOwner);
    IF NOT EXISTS(SELECT 1 FROM [Planning].[PlannerSettings] WITH(UPDLOCK,HOLDLOCK) WHERE Id=1)
        INSERT [Planning].[PlannerSettings]([Id]) VALUES(1);
    COMMIT;
END;
