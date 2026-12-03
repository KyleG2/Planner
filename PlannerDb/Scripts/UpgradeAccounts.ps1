param([string]$Server='(localdb)\MSSQLLocalDB',[string]$Database='PlannerDb')
$ErrorActionPreference='Stop'
$projectDirectory=Split-Path $PSScriptRoot -Parent
# Run against a backed-up database with the preceding planning upgrade applied.
# All ownership/schema/procedure changes commit together. Existing records are
# assigned to a reserved initial owner, claimed only by the administrator CLI.
$script=Get-Content -LiteralPath (Join-Path $PSScriptRoot 'OwnershipMigration.sql') -Raw
$script+="`nIF EXISTS(SELECT 1 FROM sys.security_policies WHERE name=N'OwnerPolicy' AND schema_id=SCHEMA_ID(N'PlanningInternal')) DROP SECURITY POLICY [PlanningInternal].[OwnerPolicy];`nGO`n"
# The current predicate includes a lookup for retired demo owners. Ordinary planners keep this
# registry empty, but it must exist before the schema-bound predicate can be created.
$demoRegistry=(Get-Content -LiteralPath (Join-Path $projectDirectory 'Tables/DemoSessions.sql') -Raw) -replace '(?im)^GO\s*$',''
$script+="`nIF OBJECT_ID(N'PlanningInternal.DemoSessions',N'U') IS NULL BEGIN`n$demoRegistry`nEND;`nGO`n"
foreach($table in @('CardioSessions','HabitBooks','HabitRecords','EntryOutcomes')) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory "Tables/$table.sql") -Raw
    $script+="`nIF OBJECT_ID(N'Planning.$table',N'U') IS NULL BEGIN`n$definition`nEND;`nGO`n"
}
$script+="`nIF NOT EXISTS(SELECT 1 FROM sys.indexes WHERE object_id=OBJECT_ID(N'Planning.HabitBooks') AND name=N'UX_HabitBooks_Month') CREATE UNIQUE INDEX [UX_HabitBooks_Month] ON [Planning].[HabitBooks]([OwnerId],[Month]) WHERE [Month] IS NOT NULL;`nGO`n"
# Seed only the exact completed occurrence; older inactive dates are not assumed completed.
$script+="`nINSERT Planning.EntryOutcomes(OwnerId,EntryId,[Date],IsFulfilled) SELECT OwnerId,Id,CompletedThroughDate,1 FROM Planning.PlannerEntries e WHERE CompletedThroughDate IS NOT NULL AND NOT EXISTS(SELECT 1 FROM Planning.EntryOutcomes o WHERE o.EntryId=e.Id AND o.[Date]=e.CompletedThroughDate);`nGO`n"
$script+=(Get-Content -LiteralPath (Join-Path $projectDirectory 'Migrations/20261011-DayPlan.sql') -Raw)+"`nGO`n"
foreach($path in @('Security/OwnerPredicate.sql','Stored Procedures/Workouts/CardioSession.sql','Stored Procedures/Workouts/SearchCardio.sql','Stored Procedures/Internal/ProvisionOwner.sql',
    'Stored Procedures/Workouts/CreateWorkout.sql','Stored Procedures/Workouts/SaveWorkout.sql',
    'Stored Procedures/Habits/HabitState.sql','Stored Procedures/Habits/SaveHabitBook.sql','Stored Procedures/Habits/SetHabitRecord.sql','Stored Procedures/Entries/GetPlannerData.sql','Stored Procedures/Entries/SavePlannerEntry.sql','Stored Procedures/Entries/ApplyPlannerEntryAction.sql')) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory $path) -Raw
    $script+="`n"+($definition -replace 'CREATE (PROCEDURE|FUNCTION)','CREATE OR ALTER $1')+"`nGO`n"
}
$script+=(Get-Content -LiteralPath (Join-Path $projectDirectory 'Security/OwnerPolicy.sql') -Raw)+"`nGO`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript=Join-Path ([IO.Path]::GetTempPath()) ('planner-accounts-upgrade-'+[guid]::NewGuid().ToString('N')+'.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if($LASTEXITCODE-ne 0){throw 'Account upgrade failed; the transaction was rolled back.'}
} finally {Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue}
