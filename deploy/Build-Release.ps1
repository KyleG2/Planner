param([string]$ReleaseId = ('planner-' + (Get-Date -Format 'yyyyMMdd-HHmmss')))
$ErrorActionPreference = 'Stop'
if ($ReleaseId -notmatch '^planner-[A-Za-z0-9-]{1,64}$') { throw 'Use a release name beginning planner- and containing only letters, numbers and hyphens.' }
$plannerRoot = Split-Path $PSScriptRoot -Parent
$outputRoot = Join-Path $PSScriptRoot 'artifacts'
$release = Join-Path $outputRoot $ReleaseId
if (Test-Path -LiteralPath $release) { throw 'This release directory already exists. Choose a new release name.' }
New-Item -ItemType Directory -Path $release -Force | Out-Null
$projects = [ordered]@{ web='Planner App/Planner App.csproj'; api='Planner.Api/Planner.Api.csproj'; accounts='Planner.Accounts/Planner.Accounts.csproj'; maintenance='Planner.Deployment/Planner.Deployment.csproj' }
foreach ($name in $projects.Keys) {
    & dotnet publish (Join-Path $plannerRoot $projects[$name]) --configuration Release --no-self-contained -p:UseAppHost=false -m:1 /nr:false --output (Join-Path $release $name) --nologo
    if ($LASTEXITCODE -ne 0) { throw "Publishing $name failed. This incomplete release must not be installed." }
    # Development settings contain workstation-specific URLs and must not ship.
    Get-ChildItem -LiteralPath (Join-Path $release $name) -Filter 'appsettings*.json' -File | ForEach-Object { Remove-Item -LiteralPath $_.FullName }
    if ($name -in @('web','api')) {
        [IO.File]::WriteAllText((Join-Path $release "$name/appsettings.json"), '{"Logging":{"LogLevel":{"Default":"Information","Microsoft.AspNetCore":"Warning"}},"AllowedHosts":"localhost"}', [Text.UTF8Encoding]::new($false))
    }
}
$operations = Join-Path $release 'ops'
New-Item -ItemType Directory -Path $operations | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'planner_server.py') -Destination $operations
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'systemd') -Destination $operations -Recurse
Copy-Item -LiteralPath (Join-Path $plannerRoot 'PlannerDb/Migrations') -Destination $operations -Recurse
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'README.md') -Destination (Join-Path $release 'DEPLOYMENT.md')
Copy-Item -LiteralPath (Join-Path $plannerRoot 'docs/Day-plan-2026-10-11.md') -Destination (Join-Path $release 'RELEASE-NOTES.md')
Copy-Item -LiteralPath (Join-Path $plannerRoot 'docs/UI-refinements-2026-10-11.md') -Destination $release
# Historical review images are optional and intentionally omitted from portfolio exports.
foreach($image in @('habit-grid-phone.png','day-plan-phone.jpg','day-plan-desktop.jpg')){
    $sourceImage=Join-Path $plannerRoot ('docs/'+$image)
    if(Test-Path -LiteralPath $sourceImage -PathType Leaf){Copy-Item -LiteralPath $sourceImage -Destination $release}
}
# Changes to SQL or Identity definitions require an explicit reviewed migration.
$schemaDirectories = @('Tables','Stored Procedures','Functions','Indexes','Security','Types')
$schemaFiles = foreach ($directory in $schemaDirectories) { Get-ChildItem -LiteralPath (Join-Path $plannerRoot "PlannerDb/$directory") -Filter *.sql -File -Recurse }
$schemaFiles += Get-ChildItem -LiteralPath (Join-Path $plannerRoot 'Planner.Identity') -Filter '*DbContext.cs' -File
$schemaFiles += Get-Item -LiteralPath (Join-Path $plannerRoot 'Planner.Identity/PlannerUser.cs')
$schemaText = ($schemaFiles | Sort-Object FullName | ForEach-Object {
    $_.FullName.Substring($plannerRoot.Length).Replace('\','/') + ':' + (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}) -join "`n"
$sha = [System.Security.Cryptography.SHA256]::Create()
try { $schemaHash = ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($schemaText)))).Replace('-','').ToLowerInvariant() } finally { $sha.Dispose() }
$files = [ordered]@{}
Get-ChildItem -LiteralPath $release -Recurse -File | Sort-Object FullName | ForEach-Object {
    $files[$_.FullName.Substring($release.Length + 1).Replace('\','/')] = (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$manifest = @{ release=$ReleaseId; schema=$schemaHash; target='ubuntu-24.04-x64'; runtime='aspnetcore-10.0'; files=$files } | ConvertTo-Json -Depth 5
[IO.File]::WriteAllText((Join-Path $release 'release.json'), $manifest, [Text.UTF8Encoding]::new($false))
$archive = Join-Path $outputRoot "$ReleaseId.tar.gz"
& tar -czf $archive -C $outputRoot $ReleaseId
if ($LASTEXITCODE -ne 0) { throw 'Archive creation failed.' }
Write-Host "Release: $archive"
Write-Host ('SHA256: ' + (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host 'This contains program files only. Export your database separately, with Export-Database.ps1.'
