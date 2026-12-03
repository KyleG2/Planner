param([string]$Server='(localdb)\MSSQLLocalDB',[string]$Database='PlannerDb')
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
& (Join-Path $PSScriptRoot 'UpgradeRepeatPatterns.ps1') -Server $Server -Database $Database
$sql="SET XACT_ABORT ON; SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; BEGIN TRANSACTION;`nGO`n"
foreach($table in @('DailyPlanHistory','PlannedWorkoutSessions','PermanentListDates','AppointmentTransfers','PlanHistoryProgress','RetiredPlanSources')){
 $definition=(Get-Content -LiteralPath (Join-Path $project ("Tables/"+$table+".sql")) -Raw).Replace("'","''")
 $sql+="IF OBJECT_ID(N'Planning."+$table+"') IS NULL EXEC(N'"+$definition+"');`nGO`n"
}
$policy=(Get-Content -LiteralPath (Join-Path $project 'Security/PlanHistoryOwnerPolicy.sql') -Raw).Replace("'","''")
$sql+="IF NOT EXISTS(SELECT 1 FROM sys.security_policies WHERE name='PlanHistoryOwnerPolicy') EXEC(N'"+$policy+"');`nGO`n"
foreach($path in @('Stored Procedures/Plans/ArchivePlanSource.sql','Stored Procedures/Routines/DeleteRoutine.sql','Stored Procedures/Plans/RecordHistoricalProgress.sql','Stored Procedures/Entries/ApplyPlannerEntryAction.sql','Stored Procedures/Plans/CheckPlanItem.sql','Stored Procedures/Plans/PlanFeatures.sql','Stored Procedures/Entries/GetPlannerData.sql','Stored Procedures/Plans/GetPlanState.sql','Stored Procedures/Plans/OpenPlanWorkout.sql')){
 $sql+=((Get-Content -LiteralPath (Join-Path $project $path) -Raw)-replace 'CREATE PROCEDURE','CREATE OR ALTER PROCEDURE')+"`nGO`n"
}
$sql+="IF EXISTS(SELECT 1 FROM sys.tables t WHERE t.name IN('DailyPlanHistory','PlannedWorkoutSessions','PermanentListDates','AppointmentTransfers','PlanHistoryProgress','RetiredPlanSources') AND SCHEMA_NAME(t.schema_id)='Planning' AND (SELECT COUNT(*)FROM sys.security_predicates p WHERE p.target_object_id=t.object_id)<>3) THROW 51600,'History owner policies are incomplete; do not run the app until repaired.',1;`nGO`n"
$sql+="COMMIT TRANSACTION;`nGO`n"
$target=Join-Path ([IO.Path]::GetTempPath()) ('planner-history-'+[guid]::NewGuid().ToString('N')+'.sql')
try{Set-Content -LiteralPath $target -Value $sql -Encoding utf8;& sqlcmd -S $Server -d $Database -E -l 5 -b -i $target;if($LASTEXITCODE -ne 0){throw 'Planning upgrade failed; its transaction was rolled back.'}}
finally{Remove-Item -LiteralPath $target -ErrorAction SilentlyContinue}
