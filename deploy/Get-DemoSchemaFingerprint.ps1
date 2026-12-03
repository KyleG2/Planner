# Stable source fingerprint: DACPAC ZIP metadata can change even when the schema does not.
param([string]$ProjectRoot=(Split-Path -Parent $PSScriptRoot))
$ErrorActionPreference='Stop'
$root=[IO.Path]::GetFullPath($ProjectRoot)
$files=@(Get-ChildItem -LiteralPath (Join-Path $root 'PlannerDb') -Filter '*.sql' -File -Recurse | Where-Object {$_.FullName -notmatch '[\\/](bin|obj)[\\/]'})
foreach($relative in @('PlannerDb/PlannerDb.sqlproj','Planner.Identity/PlannerUser.cs','Planner.Identity/Planner.Identity.csproj','Directory.Build.props')){
    $files+=Get-Item -LiteralPath (Join-Path $root $relative)
}
$sha=[Security.Cryptography.SHA256]::Create()
try {
    $lines=foreach($file in $files | Sort-Object FullName){
        $name=$file.FullName.Substring($root.Length+1).Replace('\','/')
        $content=[IO.File]::ReadAllText($file.FullName).Replace("`r`n","`n")
        $hash=([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($content)))).Replace('-','').ToLowerInvariant()
        $name+':'+$hash
    }
    ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($lines -join "`n"))))).Replace('-','').ToLowerInvariant()
} finally {$sha.Dispose()}
