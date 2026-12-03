param([string]$Server='(localdb)\MSSQLLocalDB',[string]$Database='PlannerDb')
$ErrorActionPreference='Stop'
$projectDirectory=Split-Path $PSScriptRoot -Parent
# The current routine editor/deletion procedures share the exercise catalogue.
& (Join-Path $PSScriptRoot 'UpgradeWorkouts.ps1') -Server $Server -Database $Database
$script=@'
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
SET LOCK_TIMEOUT 30000;
BEGIN TRANSACTION;
GO
'@
foreach($name in @('PlannerEntries','PlannerEntryItems','PlannerEntryProgress','PlannerEntryTimes','PlannerEntryDates')) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory "Tables/$name.sql") -Raw
    $script+="`nIF OBJECT_ID(N'Planning.$name',N'U') IS NULL BEGIN`n$definition`nEND;`nGO`n"
}
$script+=@'
IF COL_LENGTH(N'Planning.PlannerEntries',N'IsAllDay') IS NULL
    ALTER TABLE [Planning].[PlannerEntries] ADD [IsAllDay] BIT NOT NULL CONSTRAINT [DF_PlannerEntries_AllDay] DEFAULT 0 WITH VALUES;
IF COL_LENGTH(N'Planning.PlannerEntries',N'IntervalEvery') IS NULL
    ALTER TABLE [Planning].[PlannerEntries] ADD [IntervalEvery] INT NULL,[IntervalUnit] CHAR(1) NULL,[IntervalStartDate] DATE NULL;
GO
IF OBJECT_ID(N'Planning.CK_PlannerEntries_AllDay',N'C') IS NULL
    ALTER TABLE [Planning].[PlannerEntries] ADD CONSTRAINT [CK_PlannerEntries_AllDay] CHECK ([IsAllDay]=0 OR ([Type]='A' AND [Time] IS NULL AND [EndTime] IS NULL AND [SameTimeEveryDay]=1));
IF OBJECT_ID(N'Planning.CK_PlannerEntries_Interval',N'C') IS NULL
    ALTER TABLE [Planning].[PlannerEntries] ADD CONSTRAINT [CK_PlannerEntries_Interval] CHECK (
        ([IntervalEvery] IS NULL AND [IntervalUnit] IS NULL AND [IntervalStartDate] IS NULL)
        OR ([IntervalEvery] IS NOT NULL AND [IntervalEvery] BETWEEN 1 AND 999 AND [IntervalUnit] IS NOT NULL AND [IntervalUnit] IN ('D','W','M','Y') AND [IntervalStartDate] IS NOT NULL
            AND [Type] IN ('R','T','A') AND [IsRecurring]=1 AND [DayKind] IS NULL AND [WeekdayMask] IS NULL AND [WeekdayMode] IS NULL));
GO
'@
$script+="`n"+(Get-Content -LiteralPath (Join-Path $projectDirectory 'Migrations/20261119-RoutineIntervals.sql') -Raw)+"`nGO`n"
foreach($path in @('Stored Procedures/Schedule/GetScheduleData.sql','Functions/EntryOccursOn.sql','Functions/LatestEntryOccurrence.sql',
    'Stored Procedures/Entries/GetPlannerData.sql','Stored Procedures/Entries/SavePlannerEntry.sql',
    'Stored Procedures/Entries/ApplyPlannerEntryAction.sql','Stored Procedures/Routines/DeleteRoutine.sql',
    'Stored Procedures/Routines/ApplyRoutineEdit.sql','Stored Procedures/Schedule/ApplyScheduleEdit.sql')) {
    $definition=Get-Content -LiteralPath (Join-Path $projectDirectory $path) -Raw
    $script+="`n"+($definition -replace 'CREATE (PROCEDURE|FUNCTION)','CREATE OR ALTER $1')+"`nGO`n"
}
$script+="`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript=Join-Path ([IO.Path]::GetTempPath()) ('planner-entries-upgrade-'+[guid]::NewGuid().ToString('N')+'.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if($LASTEXITCODE-ne 0){throw 'Planning upgrade failed; the transaction was rolled back.'}
} finally {Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue}
