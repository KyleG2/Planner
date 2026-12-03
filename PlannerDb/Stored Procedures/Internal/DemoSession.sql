-- Narrow validator shared by both hosts, called with identifiers from a protected login ticket.
-- Polling reads do not touch LastActiveAtUtc; expired sessions can never be revived by activity.
CREATE PROCEDURE [PlanningInternal].[DemoSession]
    @Id UNIQUEIDENTIFIER, @OwnerId UNIQUEIDENTIFIER, @Action VARCHAR(10)='Read'
AS
BEGIN
    SET NOCOUNT ON;
    IF @Action NOT IN ('Read','Touch','End') THROW 51000,'Invalid demo action.',1;
    DECLARE @Now DATETIME2(3)=SYSUTCDATETIME();
    IF @Action='End'
        UPDATE [PlanningInternal].[DemoSessions] SET State='Ended'
            WHERE Id=@Id AND OwnerId=@OwnerId AND State='Active';
    IF @Action='Touch'
        UPDATE [PlanningInternal].[DemoSessions] SET LastActiveAtUtc=SYSUTCDATETIME()
            WHERE Id=@Id AND OwnerId=@OwnerId AND State='Active' AND ExpiresAtUtc>SYSUTCDATETIME()
              AND DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)>SYSUTCDATETIME();
    SET @Now=SYSUTCDATETIME();
    SELECT Id,OwnerId,StartedAtUtc,LastActiveAtUtc,ExpiresAtUtc,IdleMinutes,SeedVersion
        FROM [PlanningInternal].[DemoSessions]
        WHERE Id=@Id AND OwnerId=@OwnerId AND State='Active' AND ExpiresAtUtc>@Now
            AND DATEADD(MINUTE,IdleMinutes,LastActiveAtUtc)>@Now;
END;
