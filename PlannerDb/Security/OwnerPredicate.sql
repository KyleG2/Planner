-- PlannerDb/Security/OwnerPredicate.sql
-- Row-level security predicate comparing each private row OwnerId with PlannerOwnerId in SQL
-- session context. PlannerConnectionFactory sets that validated account GUID before executing
-- planning procedures.

CREATE FUNCTION [PlanningInternal].[OwnerPredicate](@OwnerId UNIQUEIDENTIFIER)
RETURNS TABLE WITH SCHEMABINDING
AS RETURN SELECT 1 AS Allowed
WHERE @OwnerId = CONVERT(UNIQUEIDENTIFIER,SESSION_CONTEXT(N'PlannerOwnerId'))
AND (TRY_CONVERT(BIT,SESSION_CONTEXT(N'PlannerDemoCleanup'))=1 OR NOT EXISTS
    (SELECT 1 FROM [PlanningInternal].[DemoSessions] d WHERE d.OwnerId=@OwnerId
     AND (d.State<>'Active' OR d.ExpiresAtUtc<=SYSUTCDATETIME()
          OR DATEADD(MINUTE,d.IdleMinutes,d.LastActiveAtUtc)<=SYSUTCDATETIME())));
