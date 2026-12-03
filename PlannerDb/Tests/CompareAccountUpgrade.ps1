param([string]$Server='(localdb)\PlannerEditorValidation',[string]$Database='PlannerAccountsPreservation')
# Run only against a disposable restore, never the live planner database.
$ErrorActionPreference='Stop'
if($Database-ne 'PlannerAccountsPreservation'){throw 'Use the dedicated preservation fixture database.'}
$projectDirectory=Split-Path $PSScriptRoot -Parent
$inventory=@'
SET NOCOUNT ON;
EXEC sys.sp_set_session_context @key=N'PlannerOwnerId',@value=N'00000000-0000-0000-0000-000000000001';
DECLARE @Sql NVARCHAR(MAX);
SELECT @Sql=STRING_AGG(CONVERT(NVARCHAR(MAX),N'SELECT N'''+t.name+N''' AS [Table],COUNT_BIG(*) AS [Rows],CHECKSUM_AGG(BINARY_CHECKSUM('+cols.Names+N')) AS [Checksum] FROM [Planning].'+QUOTENAME(t.name)),N' UNION ALL ')
FROM sys.tables t JOIN sys.schemas s ON s.schema_id=t.schema_id
CROSS APPLY (SELECT STRING_AGG(CONVERT(NVARCHAR(MAX),QUOTENAME(c.name)),N',') WITHIN GROUP(ORDER BY c.column_id) Names
    FROM sys.columns c WHERE c.object_id=t.object_id AND c.name<>N'OwnerId'
    AND NOT (t.name=N'PlannerEntries' AND c.name IN (N'IsAllDay',N'IntervalEvery',N'IntervalUnit',N'IntervalStartDate'))) cols
WHERE s.name=N'Planning' AND t.name NOT IN(N'CardioSessions',N'HabitBooks',N'HabitRecords',N'EntryOutcomes');
SET @Sql=N'SELECT * FROM ('+@Sql+N') AS inventory ORDER BY [Table];';
EXEC(@Sql);
'@
$before=@(& sqlcmd -S $Server -d $Database -E -b -W -Q $inventory)
if($LASTEXITCODE-ne 0){throw 'Could not read the pre-upgrade inventory.'}
& (Join-Path $projectDirectory 'Scripts/UpgradePlanningEntries.ps1') -Server $Server -Database $Database
& (Join-Path $projectDirectory 'Scripts/UpgradeAccounts.ps1') -Server $Server -Database $Database
$after=@(& sqlcmd -S $Server -d $Database -E -b -W -Q $inventory)
if($LASTEXITCODE-ne 0){throw 'Could not read the post-upgrade inventory.'}
if(Compare-Object $before $after){throw 'An existing table changed during migration. Compare with the backup before proceeding.'}
Write-Output 'Upgrade passed: every existing table retained its row count and data checksum.'
