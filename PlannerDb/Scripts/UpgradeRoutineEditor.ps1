param(
    [string]$Server = '(localdb)\MSSQLLocalDB',
    [string]$Database = 'PlannerDb'
)
# Additive upgrade for an existing database built from the previous PlannerDb
# project. Use the SQL project Publish action for a brand-new database.
$ErrorActionPreference = 'Stop'
# Current editor procedures use the shared exercise catalogue.
& (Join-Path $PSScriptRoot 'UpgradeWorkouts.ps1') -Server $Server -Database $Database
$projectDirectory = Split-Path $PSScriptRoot -Parent
$script = @'
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET XACT_ABORT ON;
BEGIN TRANSACTION;
IF COL_LENGTH(N'Planning.Routines', N'Version') IS NULL
    ALTER TABLE [Planning].[Routines] ADD [Version] ROWVERSION NOT NULL;
GO
'@
foreach ($relativePath in @(
    'Stored Procedures/Routines/GetRoutineById.sql',
    'Stored Procedures/Routines/ApplyRoutineEdit.sql',
    'Stored Procedures/Routines/UpdateRoutine.sql',
    'Stored Procedures/Containers/CopyContainer.sql',
    'Stored Procedures/GymRoutineItems/UpdateGymRoutineItem.sql',
    'Stored Procedures/GymRoutineItems/DeleteGymRoutineItem.sql'
)) {
    $procedure = Get-Content -LiteralPath (Join-Path $projectDirectory $relativePath) -Raw
    $script += "`n" + ($procedure -replace 'CREATE PROCEDURE', 'CREATE OR ALTER PROCEDURE') + "`nGO`n"
}
$script += "`nDROP PROCEDURE IF EXISTS [Planning].[ListRoutines];`nCOMMIT TRANSACTION;`nGO`n"
$temporaryScript = Join-Path ([IO.Path]::GetTempPath()) ('planner-editor-upgrade-' + [Guid]::NewGuid().ToString('N') + '.sql')
try {
    Set-Content -LiteralPath $temporaryScript -Value $script -Encoding utf8
    & sqlcmd -S $Server -d $Database -E -b -i $temporaryScript
    if ($LASTEXITCODE -ne 0) { throw 'Database upgrade failed. The connection transaction was rolled back.' }
} finally {
    Remove-Item -LiteralPath $temporaryScript -ErrorAction SilentlyContinue
}
