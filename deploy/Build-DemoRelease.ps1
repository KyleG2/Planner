# Application-only demo bundle. Builds the current schema, never exports a personal database,
# and packages only explicit source/configuration templates and sanitized published programs.
[CmdletBinding()]
param(
    [ValidatePattern('^planner-demo-[A-Za-z0-9-]{1,64}$')]
    [string]$ReleaseId=('planner-demo-'+(Get-Date -Format 'yyyyMMdd-HHmmss')),
    [string]$MSBuild='C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe'
)
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
$outputRoot=Join-Path $PSScriptRoot 'artifacts'
$release=Join-Path $outputRoot $ReleaseId
if(Test-Path -LiteralPath $release){throw 'Choose a new release ID; existing files are retained.'}
if(-not(Test-Path -LiteralPath $MSBuild -PathType Leaf)){throw 'Supply the Visual Studio MSBuild path with SSDT SQL 170 support.'}
& $MSBuild (Join-Path $projectRoot 'PlannerDb/PlannerDb.sqlproj') /m:1 /nologo /p:Configuration=Release /verbosity:minimal
if($LASTEXITCODE -ne 0){throw 'SQL build failed; no release was packaged.'}
New-Item -ItemType Directory -Path $release | Out-Null
foreach($pair in @(@('web','Planner App/Planner App.csproj'),@('api','Planner.Api/Planner.Api.csproj'),@('admin','Planner.DemoAdmin/Planner.DemoAdmin.csproj'),@('acceptance','Tests/DemoSessionsSql/DemoSessionsSql.csproj'))){
    $destination=Join-Path $release $pair[0]
    & dotnet publish (Join-Path $projectRoot $pair[1]) --configuration Release --no-self-contained -p:UseAppHost=false -m:1 --output $destination --nologo '-warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904'
    if($LASTEXITCODE -ne 0){throw 'Publish/dependency audit failed. The incomplete directory is retained; do not install it.'}
    Get-ChildItem -LiteralPath $destination -Filter 'appsettings*.json' -File | ForEach-Object {Remove-Item -LiteralPath $_.FullName}
    if($pair[0] -in @('web','api')){
        [IO.File]::WriteAllText((Join-Path $destination 'appsettings.json'),'{"Logging":{"LogLevel":{"Default":"Information","Microsoft.AspNetCore":"Warning"}},"AllowedHosts":"localhost"}',[Text.UTF8Encoding]::new($false))
    }
}
$schema=Join-Path $release 'schema'; New-Item -ItemType Directory -Path $schema | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'PlannerDb/bin/Release/PlannerDb.dacpac') -Destination $schema
$ops=Join-Path $release 'ops'; New-Item -ItemType Directory -Path $ops | Out-Null
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'maintenance.caddy') -Destination $ops
& (Join-Path $PSScriptRoot '../PlannerDb/Scripts/BuildPlanManagementUpgrade.ps1') -OutputPath (Join-Path $ops 'plan-management.sql')
if ((Get-FileHash -LiteralPath (Join-Path $ops 'plan-management.sql')).Hash -ne '70a386fe6c777731611b862fa8b7bbea9a1102ea7d32f597feb00e4b67e2a2f6') {
    throw 'Review the updated plan migration before packaging.'
}
foreach($file in @('demo_server.py','prepare_login_portal.py','planner-demo-api.service','planner-demo-web.service','Caddyfile.example','Caddyfile.integrated.example','RUNBOOK.md','LOGIN-INTEGRATION.md')){
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot ('demo/'+$file)) -Destination $ops
}
# Keep the packaged guide's relative links usable outside the source checkout.
$guide=Get-Content -LiteralPath (Join-Path $ops 'RUNBOOK.md') -Raw
[IO.File]::WriteAllText((Join-Path $ops 'RUNBOOK.md'),$guide.Replace('../../docs/','../docs/'),[Text.UTF8Encoding]::new($false))
$releaseDocs=Join-Path $release 'docs'; New-Item -ItemType Directory -Path $releaseDocs | Out-Null
foreach($name in @('Repository-review-2026-12-02.md','Demo-samples-and-lifecycle-2026-12-02.md','Public-demo-hosting.md')){
    $text=Get-Content -LiteralPath (Join-Path $projectRoot ('docs/'+$name)) -Raw
    [IO.File]::WriteAllText((Join-Path $releaseDocs $name),$text.Replace('../deploy/demo/RUNBOOK.md','../ops/RUNBOOK.md').Replace('../deploy/demo/LOGIN-INTEGRATION.md','../ops/LOGIN-INTEGRATION.md'),[Text.UTF8Encoding]::new($false))
}
$files=[ordered]@{}
foreach($file in Get-ChildItem -LiteralPath $release -Recurse -File | Sort-Object FullName){
    if($file.Name -match '(?i)\.(bak|bacpac|pfx|pem|key|user|private\.json)$'){throw 'A private file was found in the release. Stop and inspect.'}
    $files[$file.FullName.Substring($release.Length+1).Replace('\','/')]=(Get-FileHash -LiteralPath $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}
$schemaFingerprint=& (Join-Path $PSScriptRoot 'Get-DemoSchemaFingerprint.ps1') -ProjectRoot $projectRoot
$manifest=@{release=$ReleaseId; runtime='aspnetcore-10.0'; target='ubuntu-x64'; schema=$schemaFingerprint; dacpac=$files['schema/PlannerDb.dacpac']; files=$files} | ConvertTo-Json -Depth 6
[IO.File]::WriteAllText((Join-Path $release 'release.json'),$manifest,[Text.UTF8Encoding]::new($false))
$archive=Join-Path $outputRoot ($ReleaseId+'.tar.gz')
& tar -czf $archive -C $outputRoot $ReleaseId
if($LASTEXITCODE -ne 0){throw 'Archive creation failed.'}
Write-Host "Demo release: $archive"
Write-Host ('SHA256: '+(Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant())
Write-Host 'Prepared locally only. SQL/Ubuntu/device acceptance and publication approval are still required.'
