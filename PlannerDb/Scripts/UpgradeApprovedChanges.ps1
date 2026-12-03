param(
    [string]$Server='(localdb)\MSSQLLocalDB',
    [string]$Database='PlannerDb',
    [string]$OutputScript
)
# Run against a restored backup first. This upgrade assumes the previous plan-history upgrade.
# -OutputScript writes a reviewable script without opening or changing any database.
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$sql="SET XACT_ABORT ON; SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; SET LOCK_TIMEOUT 30000; BEGIN TRANSACTION;`nGO`n"
$sql+="IF OBJECT_ID(N'Planning.RetiredPlanSources',N'U') IS NULL OR OBJECT_ID(N'Planning.HabitBooks',N'U') IS NULL OR OBJECT_ID(N'Planning.HabitRecords',N'U') IS NULL OR OBJECT_ID(N'PlanningInternal.OwnerPredicate') IS NULL OR OBJECT_ID(N'Planning.SavePlanTiming',N'P') IS NULL THROW 51800,'Apply the preceding identity, habits and plan-history upgrades first.',1;`nGO`n"
$table=(Get-Content -LiteralPath (Join-Path $project 'Tables/EditorDrafts.sql') -Raw)-replace '(?im)^GO\s*$',''
$sql+="IF OBJECT_ID(N'Planning.EditorDrafts',N'U') IS NULL EXEC(N'"+$table.Replace("'","''")+"');`nGO`n"
$policy=Get-Content -LiteralPath (Join-Path $project 'Security/EditorDraftOwnerPolicy.sql') -Raw
$sql+="IF NOT EXISTS(SELECT 1 FROM sys.security_policies WHERE name='EditorDraftOwnerPolicy' AND schema_id=SCHEMA_ID('PlanningInternal')) EXEC(N'"+$policy.Replace("'","''")+"');`nGO`n"
foreach($tableName in @('Routines','PlannerEntries')){
    $sql+="IF COL_LENGTH('Planning.$tableName','ScheduleOptions') IS NULL ALTER TABLE Planning.[$tableName] ADD ScheduleOptions NVARCHAR(MAX) NULL, RuleFrom DATE NULL;`nGO`n"
}
foreach($tableName in @('PlannerEntryDates','RoutineDateOverrides')){
    $sql+="IF COL_LENGTH('Planning.$tableName','OverrideTime') IS NULL ALTER TABLE Planning.[$tableName] ADD OverrideTime BIT NOT NULL DEFAULT 0, [Time] TIME(0) NULL;`nGO`n"
}
$sql+="IF COL_LENGTH('Planning.PermanentListDates','OverrideTime') IS NULL ALTER TABLE Planning.PermanentListDates ADD OverrideTime BIT NOT NULL DEFAULT 1;`nGO`n"
foreach($name in @('AssignmentMatches','EntryOccursOn','LatestEntryOccurrence')){
    $definition=Get-Content -LiteralPath (Join-Path $project ("Functions/$name.sql")) -Raw
    $sql+=($definition -replace 'CREATE FUNCTION','CREATE OR ALTER FUNCTION')+"`nGO`n"
}
foreach($path in @('Plans/ReadAssignment','Plans/SaveAssignment','Plans/PlanFeatures','Plans/GetPlanState','Schedule/GetScheduleData','Schedule/ApplyScheduleEdit','Entries/GetPlannerData','Entries/ApplyPlannerEntryAction','Entries/SavePlannerEntry','Habits/HabitState','Drafts/LockPlanningGraph','Drafts/EditorDraftSource','Drafts/CommitStructuralDraft','Drafts/EditorDraft','Habits/SaveHabitBook','Habits/SetHabitRecord')){
    $definition=Get-Content -LiteralPath (Join-Path $project ('Stored Procedures/'+$path+'.sql')) -Raw
    $sql+=($definition -replace 'CREATE PROCEDURE','CREATE OR ALTER PROCEDURE')+"`nGO`n"
}
$sql+="REVOKE SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[Planning] FROM [PlannerApplication];`nGO`n"
$sql+="REVOKE UPDATE ON OBJECT::[Planning].[EditorDrafts] FROM [PlannerApplication];`nGO`n"
$sql+=(Get-Content -LiteralPath (Join-Path $project 'Security/Permissions/PlannerApplication.sql') -Raw)+"`nGO`n"
$sql+="IF (SELECT COUNT(*) FROM sys.security_predicates WHERE target_object_id=OBJECT_ID(N'Planning.EditorDrafts'))<>3 THROW 51800,'Draft owner predicates are incomplete.',1;`nGO`nCOMMIT TRANSACTION;`nGO`n"
if($OutputScript){
    Set-Content -LiteralPath $OutputScript -Value $sql -Encoding utf8
    Write-Output $OutputScript
    return
}
$target=Join-Path ([IO.Path]::GetTempPath()) ('planner-approved-'+[guid]::NewGuid().ToString('N')+'.sql')
try{
    Set-Content -LiteralPath $target -Value $sql -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -l 5 -b -i $target
    if($LASTEXITCODE -ne 0){throw 'Approved-changes upgrade failed; its transaction was rolled back.'}
    Write-Output 'Draft and habit upgrade completed. EF cutover remains controlled by PlanningPersistence:UseEfCore.'
}finally{Remove-Item -LiteralPath $target -ErrorAction SilentlyContinue}
