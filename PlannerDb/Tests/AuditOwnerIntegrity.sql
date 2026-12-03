-- Read-only administrator audit. No owner values or personal data are returned.
SET NOCOUNT ON;
IF EXISTS(SELECT 1 FROM sys.security_policies WHERE is_enabled=1)
 THROW 51600,'Run the owner audit on an administrator-only restored test copy with owner policies disabled there. Active row filtering would hide orphan owners.',1;
IF OBJECT_ID(N'[Identity].AspNetUsers') IS NULL
BEGIN SELECT N'Account tables are not present here; inspect the configured account database.' AS Finding;RETURN;END;
DECLARE @SQL NVARCHAR(MAX)=N'';
SELECT @SQL=@SQL+N'SELECT N'''+REPLACE(t.name,'''','''''')+N''' AS [Table],COUNT_BIG(*) AS OrphanRows FROM [Planning].'+QUOTENAME(t.name)+N' p WHERE NOT EXISTS(SELECT 1 FROM dbo.AspNetUsers u WHERE u.Id=p.OwnerId);'
FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
WHERE s.name=N'Planning' AND EXISTS(SELECT 1 FROM sys.columns c WHERE c.object_id=t.object_id AND c.name=N'OwnerId');
EXEC sys.sp_executesql @SQL;
