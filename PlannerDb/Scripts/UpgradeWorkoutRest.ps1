param([string]$Server = '(localdb)\MSSQLLocalDB', [string]$Database = 'PlannerDb')
$ErrorActionPreference = 'Stop'
$migration = Join-Path $PSScriptRoot '../Migrations/20261011-WorkoutRest.sql'
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('planner-rest-' + [guid]::NewGuid().ToString('N') + '.sql')
try {
    $sql = "SET ANSI_NULLS ON;`nSET QUOTED_IDENTIFIER ON;`nSET XACT_ABORT ON;`nSET LOCK_TIMEOUT 30000;`nBEGIN TRANSACTION;`nGO`n"
    $sql += Get-Content -LiteralPath $migration -Raw
    $sql += "`nCOMMIT TRANSACTION;`nGO`n"
    Set-Content -LiteralPath $temporary -Value $sql -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporary
    if ($LASTEXITCODE -ne 0) { throw 'Workout rest upgrade failed; the transaction was rolled back.' }
    Write-Host 'Workout rest upgrade completed. Existing workout data has been preserved.'
} finally { Remove-Item -LiteralPath $temporary -ErrorAction SilentlyContinue }
