param(
    [string]$Server = '(localdb)\MSSQLLocalDB',
    [string]$Database = 'PlannerDb'
)
# Additive, repeatable upgrade from the routine editor schema. New installs can
# simply publish PlannerDb.sqlproj with its post-deployment seed enabled.
$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$script = @'
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO
'@
foreach ($name in @('PlannerSettings', 'CalendarDayOverrides', 'BankHolidays', 'BankHolidaySync', 'RoutineSchedules', 'RoutineDateOverrides')) {
    $definition = Get-Content -LiteralPath (Join-Path $projectDirectory "Tables/$name.sql") -Raw
    $script += "`nIF OBJECT_ID(N'Planning.$name', N'U') IS NULL`nBEGIN`n$definition`nEND;`nGO`n"
}
$script += "`n" + (Get-Content -LiteralPath (Join-Path $projectDirectory 'Migrations/20261119-RoutineIntervals.sql') -Raw) + "`nGO`n"
foreach ($name in @('CalendarDateChanges', 'BankHolidayList')) {
    $definition = Get-Content -LiteralPath (Join-Path $projectDirectory "Types/$name.sql") -Raw
    $escaped = $definition.Replace("'", "''")
    $script += "`nIF TYPE_ID(N'Planning.$name') IS NULL EXEC(N'$escaped');`nGO`n"
}
foreach ($relativePath in @(
    'Stored Procedures/Schedule/GetScheduleData.sql',
    'Stored Procedures/Schedule/ApplyScheduleEdit.sql',
    'Stored Procedures/Schedule/ReplaceBankHolidays.sql',
    'Stored Procedures/Routines/DeleteRoutine.sql'
)) {
    $procedure = Get-Content -LiteralPath (Join-Path $projectDirectory $relativePath) -Raw
    $script += "`n" + ($procedure -replace 'CREATE PROCEDURE', 'CREATE OR ALTER PROCEDURE') + "`nGO`n"
}
$script += "`n" + (Get-Content -LiteralPath (Join-Path $projectDirectory 'Scripts/PostDeployment.sql') -Raw) + "`nGO`n"
$permissions = Get-Content -LiteralPath (Join-Path $projectDirectory 'Security/Permissions/PlannerApplication.sql') -Raw
$permissions = [regex]::Replace($permissions, 'GRANT REFERENCES ON TYPE::\[Planning\]\.\[(\w+)\] TO \[PlannerApplication\];', { param($match) "IF TYPE_ID(N'Planning.$($match.Groups[1].Value)') IS NOT NULL EXEC(N'$($match.Value)');" })
$script += "`n" + $permissions + "`nGO`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript = Join-Path ([IO.Path]::GetTempPath()) ('planner-schedule-upgrade-' + [Guid]::NewGuid().ToString('N') + '.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if ($LASTEXITCODE -ne 0) { throw 'Schedule upgrade failed. The connection transaction was rolled back.' }
} finally {
    Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue
}
