# Local/CI checks without personal data or SQL connectivity. These are executable assertion
# harnesses; dotnet test alone would only build them and miss their checks.
[CmdletBinding()]
param([switch]$Browser, [string]$Chrome='C:\Program Files\Google\Chrome\Application\chrome.exe')
$ErrorActionPreference='Stop'
$projectRoot=Split-Path -Parent $PSScriptRoot
Push-Location $projectRoot
try {
    & node 'scripts/audit-repository.cjs'
    if($LASTEXITCODE -ne 0){throw 'Repository audit could not finish.'}
    $projects=@('Planner App/Planner App.csproj','Planner.Api/Planner.Api.csproj','Planner.Accounts/Planner.Accounts.csproj','Planner.DemoAdmin/Planner.DemoAdmin.csproj','Planner.Deployment/Planner.Deployment.csproj')
    foreach($project in $projects){
        & dotnet build $project --configuration Release -m:1 --verbosity minimal '-warnaserror:NU1900,NU1901,NU1902,NU1903,NU1904'
        if($LASTEXITCODE -ne 0){throw "Build/dependency audit failed: $project"}
    }
    foreach($name in @('ScheduleRules','Reminders','EntryRules','WorkoutRules','ApprovedChanges','PlanFeatures','BrowserOwner','ProductionHosting','DemoSessions','Signout','DemoTrafficLimits')){
        & dotnet build "Tests/$name/$name.csproj" --configuration Release -m:1 --verbosity minimal
        if($LASTEXITCODE -ne 0){throw "Assertion harness build failed: $name"}
        & dotnet "Tests/$name/bin/Release/net10.0/$name.dll"
        if($LASTEXITCODE -ne 0){throw "Assertion harness failed: $name"}
    }
    & node --test 'Tests/BrowserAccountMarker.test.cjs' 'Tests/DemoActivity.test.cjs' 'Tests/CardioRecovery.test.cjs' 'Tests/WorkoutRest.test.cjs' 'Tests/PrintingModel.test.cjs' 'Tests/ReminderPush.test.cjs' 'Tests/CalendarPreview.test.cjs'
    if($LASTEXITCODE -ne 0){throw 'Browser logic checks failed.'}
    & python 'Tests/DemoDeployment.py'
    if($LASTEXITCODE -ne 0){throw 'Demo deployment contract checks failed.'}
    & python 'Tests/LoginPortal.py'
    if($LASTEXITCODE -ne 0){throw 'Login portal isolation checks failed.'}
    & python -m unittest Tests.RetainedPreupgrade Tests.RetentionInventory Tests.RetentionPlan Tests.RetentionExecutor Tests.RetentionAdapter Tests.RetentionRunner Tests.RetentionIntegration Tests.PlannerMonitor Tests.MonitorMail
    if($LASTEXITCODE -ne 0){throw 'Backup, retention and monitoring checks failed.'}
    if($Browser){
        if(-not(Test-Path -LiteralPath $Chrome -PathType Leaf)){throw 'Supply -Chrome with the installed Chrome executable.'}
        foreach($pair in @(@('DemoBrowser','tmp/demo-interface-review'),@('ApprovedChangesBrowser','tmp/portfolio-regression'),@('PrintingBrowser','tmp/printing-regression'))){
            & dotnet build "Tests/$($pair[0])/$($pair[0]).csproj" --configuration Release -m:1 --verbosity minimal
            if($LASTEXITCODE -ne 0){throw "Browser harness build failed: $($pair[0])"}
            & dotnet "Tests/$($pair[0])/bin/Release/net10.0/$($pair[0]).dll" $pair[1]
            if($LASTEXITCODE -ne 0){throw "Razor fixture rendering failed: $($pair[0])"}
            & node "Tests/$($pair[0])/verify.cjs" $pair[1] $Chrome
            if($LASTEXITCODE -ne 0){throw "Browser checks failed: $($pair[0])"}
        }
    }
    Write-Host 'Portfolio checks passed. Persisted SQL, Ubuntu and physical-device acceptance are separate release gates.'
} finally { Pop-Location }
