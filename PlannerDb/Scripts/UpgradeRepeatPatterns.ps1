param([string]$Server = '(localdb)\MSSQLLocalDB', [string]$Database = 'PlannerDb')
# Repeatable additive upgrade. Existing rules, explicit dates and account ownership are retained.
$ErrorActionPreference = 'Stop'
$projectDirectory = Split-Path $PSScriptRoot -Parent
$script = "SET ANSI_NULLS ON;`nSET QUOTED_IDENTIFIER ON;`nSET XACT_ABORT ON;`nSET LOCK_TIMEOUT 30000;`nBEGIN TRANSACTION;`nGO`n"
$script += Get-Content -LiteralPath (Join-Path $projectDirectory 'Migrations/20261119-RoutineIntervals.sql') -Raw
foreach ($path in @('Stored Procedures/Schedule/GetScheduleData.sql', 'Stored Procedures/Schedule/ApplyScheduleEdit.sql', 'Stored Procedures/Entries/SavePlannerEntry.sql')) {
    $definition = Get-Content -LiteralPath (Join-Path $projectDirectory $path) -Raw
    $script += "`n" + ($definition -replace 'CREATE PROCEDURE', 'CREATE OR ALTER PROCEDURE') + "`nGO`n"
}
$script += "`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript = Join-Path ([IO.Path]::GetTempPath()) ('planner-repeat-patterns-' + [guid]::NewGuid().ToString('N') + '.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if ($LASTEXITCODE -ne 0) { throw 'Repeat-pattern upgrade failed. Its transaction was rolled back.' }
    Write-Host 'Repeat-pattern upgrade completed. Existing rules and date choices have been preserved.'
} finally { Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue }
