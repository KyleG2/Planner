# Produce an offline, reviewable SQL batch. No database connections.
param([Parameter(Mandatory)][string]$OutputPath)
$ErrorActionPreference = 'Stop'
$base = Join-Path $PSScriptRoot '..'
$batch = @(
    'SET XACT_ABORT ON; SET ANSI_NULLS ON; SET QUOTED_IDENTIFIER ON; BEGIN TRANSACTION;'
    'GO'
    Get-Content -Raw -LiteralPath (Join-Path $base 'Migrations/20261226-PlanManagement.sql')
    foreach ($functionName in @('AssignmentClock','LatestEntryOccurrence')) {
        $definition = Get-Content -Raw -LiteralPath (Join-Path $base "Functions/$functionName.sql")
        if ($definition -notmatch '(?m)^CREATE FUNCTION ') { throw "Unexpected function header in $functionName" }
        $definition -replace '(?m)^CREATE FUNCTION ', 'CREATE OR ALTER FUNCTION '
        'GO'
    }
    foreach ($procedure in @('Entries/GetPlannerData','Entries/SavePlannerEntry','Entries/ApplyPlannerEntryAction','Plans/GetPlanState','Plans/ReadAssignment','Plans/SaveAssignment','Plans/PlanFeatures')) {
        $definition = Get-Content -Raw -LiteralPath (Join-Path $base "Stored Procedures/$procedure.sql")
        if ($definition -notmatch '(?m)^CREATE PROCEDURE ') { throw "Unexpected procedure header in $procedure" }
        $definition -replace '(?m)^CREATE PROCEDURE ', 'CREATE OR ALTER PROCEDURE '
        'GO'
    }
    'COMMIT TRANSACTION;'
    'GO'
)
# Stable bytes across checkout platforms for the release preflight hash.
$body = ($batch -join "`n").Replace("`r`n", "`n") + "`n"
[IO.File]::WriteAllText($ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath), $body, [Text.UTF8Encoding]::new($false))
