$ErrorActionPreference = 'Stop'
$server = '(localdb)\PlannerRehearsalFixture_20261208'
$database = 'Planner_Rehearsal_20261208_170000_AppTest'
$mode = & sqlcmd -S $server -E -b -h -1 -W -Q "SET NOCOUNT ON; SELECT user_access_desc FROM sys.databases WHERE name=N'$database';"
if ($LASTEXITCODE -ne 0 -or ($mode | Out-String).Trim() -ne 'RESTRICTED_USER') { throw 'The fictional fixture is not restricted.' }
try {
    & sqlcmd -S $server -E -b -Q "ALTER DATABASE [$database] SET MULTI_USER;" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Could not open the fictional fixture for impersonation.' }
    $fixtureOutput = & sqlcmd -S $server -E -b -d $database -i (Join-Path $PSScriptRoot 'verify.sql')
    if ($LASTEXITCODE -ne 0) {
        $fixtureOutput | Select-String -Pattern '^Msg |permission|fixture|fictional|owner' | Select-Object -Last 6 | Write-Output
        throw 'The fictional limited-user permission check failed.'
    }
    Write-Output 'Limited fictional website and API users passed representative reads and owner-isolation checks.'
} finally {
    & sqlcmd -S $server -E -b -Q "ALTER DATABASE [$database] SET RESTRICTED_USER WITH ROLLBACK IMMEDIATE;" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'The fictional fixture could not be returned to restricted mode.' }
    Write-Output 'The fictional fixture was returned to restricted mode.'
}
