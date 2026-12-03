param([string]$ApiUrl = 'http://localhost:5288', [string]$MvcUrl)
# Run against the API configured for a disposable database. Test routines are
# deliberately retained for visual inspection; this never deletes a database.
$ErrorActionPreference = 'Stop'
$ApiUrl = $ApiUrl.TrimEnd('/')
$script:Checks = 0
function Assert-That($Condition, [string]$Message) {
    if (-not $Condition) { throw $Message }
    $script:Checks++
}
function New-Routine([string]$Name, [string]$Type = 'Regular') {
    (Invoke-RestMethod "$ApiUrl/api/routines" -Method Post -ContentType 'application/json' -Body (@{name=$Name;typeCode=$Type} | ConvertTo-Json)).id
}
function Read-Routine([int]$Id) { Invoke-RestMethod "$ApiUrl/api/routines/$Id" }
function Edit-Routine([int]$Id, [hashtable]$Edit, [int]$ExpectedStatus = 204) {
    if (-not $Edit.ContainsKey('expectedVersion')) { $Edit.expectedVersion = (Read-Routine $Id).version }
    $response = Invoke-WebRequest "$ApiUrl/api/routines/$Id/edits" -Method Post -ContentType 'application/json' -Body ($Edit | ConvertTo-Json -Depth 10) -SkipHttpErrorCheck
    Assert-That ($response.StatusCode -eq $ExpectedStatus) "$($Edit.action) $($Edit.kind): expected HTTP $ExpectedStatus, got $($response.StatusCode): $($response.Content)"
}

$suffix = [Guid]::NewGuid().ToString('N').Substring(0,8)
$main = New-Routine "Editor test $suffix"
$linked = New-Routine "Linked routine $suffix"
$other = New-Routine "Destination $suffix"
$gym = New-Routine "Gym test $suffix" 'Gym'

# Two requests from the same page version must not both succeed.
$sharedVersion = (Read-Routine $other).version
$client = [System.Net.Http.HttpClient]::new()
try {
    $requests = @(1,2 | ForEach-Object {
        $body = @{action='RenameRoutine';value="Destination $suffix";expectedVersion=$sharedVersion} | ConvertTo-Json
        $content = [System.Net.Http.StringContent]::new($body, [Text.Encoding]::UTF8, 'application/json')
        $client.PostAsync("$ApiUrl/api/routines/$other/edits", $content)
    })
    $responses = @($requests | ForEach-Object { $_.GetAwaiter().GetResult() })
    Assert-That ((@($responses | ForEach-Object { [int]$_.StatusCode } | Sort-Object) -join ',') -eq '204,409') 'Concurrent edits from the same version both succeeded or both failed.'
    $responses | ForEach-Object { $_.Dispose() }
} finally { $client.Dispose() }

if ($MvcUrl) {
    $response = Invoke-WebRequest "$($MvcUrl.TrimEnd('/'))/Routines/Edit/$main" -Method Post -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck
    Assert-That ($response.StatusCode -eq 400) 'The MVC edit endpoint accepted a request without an antiforgery token.'
}

$version = (Read-Routine $main).version
Edit-Routine $main @{action='Add';kind='Step';value='Last step';position=1}
Edit-Routine $main @{action='Add';kind='Step';value='First step';position=1}
Edit-Routine $main @{action='Add';kind='Container';value='Middle group';position=2}
$data = Read-Routine $main
Assert-That (($data.routineItems.position -join ',') -eq '1,2,3') 'Insertion did not produce a contiguous order.'
Assert-That ($data.routineItems[0].stepText -eq 'First step' -and $data.routineItems[2].stepText -eq 'Last step') 'Insertion shifted the wrong siblings.'
$container = $data.routineItems[1].containerId
$containerPlacement = $data.routineItems[1].id
$first = $data.routineItems[0].id
$last = $data.routineItems[2].id

Edit-Routine $main @{action='RenameRoutine';value='Must not save';expectedVersion=$version} 409
Assert-That ((Read-Routine $main).routine.name -ne 'Must not save') 'A stale edit was accepted.'
Edit-Routine $main @{action='RenameItem';itemId=$first;value='Start here'}
Edit-Routine $main @{action='RenameItem';itemId=$containerPlacement;value='Preparation'}
Edit-Routine $main @{action='Add';kind='Container';value='Nested group';parentContainerId=$container;position=1}
$nested = (Read-Routine $main).containerItems[0].containerId
Edit-Routine $main @{action='Add';kind='Step';value='Nested step';parentContainerId=$nested;position=1}
Edit-Routine $main @{action='Add';kind='Routine';sourceId=$linked;parentContainerId=$container;position=2}
$data = Read-Routine $main
$reference = $data.containerItems | Where-Object referencedRoutineId -eq $linked
Assert-That ($null -ne $reference.referencedRoutineCreatedOnUtc -and $reference.referencedRoutineTypeCode -eq 'Regular') 'Reference card metadata is incomplete.'

$before = $data.version
Edit-Routine $main @{action='Add';kind='Routine';sourceId=$linked;parentContainerId=$container;position=1} 409
$data = Read-Routine $main
Assert-That ($data.version -eq $before) 'A failed insert changed the routine version.'
Assert-That (($data.containerItems | Where-Object parentContainerId -eq $container).position -join ',' -eq '1,2') 'A failed insert left shifted siblings.'
Edit-Routine $linked @{action='Add';kind='Routine';sourceId=$main;position=1} 409
Assert-That ((Read-Routine $linked).routineItems.Count -eq 0) 'A circular routine reference was inserted.'
Edit-Routine $main @{action='Paste';kind='Container';sourceId=$container;parentContainerId=$nested;position=1} 409

Edit-Routine $other @{action='Paste';kind='Container';sourceId=$container;position=1}
$copy = Read-Routine $other
Assert-That ($copy.routineItems[0].containerId -ne $container) 'Copy reused the source container ID.'
$originalStep = (Read-Routine $main).containerItems | Where-Object stepId
$copiedStep = $copy.containerItems | Where-Object stepId
Assert-That ($copiedStep.stepId -ne $originalStep.stepId -and $copiedStep.stepText -eq 'Nested step') 'Deep copy did not create independent step content.'
Assert-That (($copy.containerItems | Where-Object referencedRoutineId).referencedRoutineId -eq $linked) 'Copy cloned or lost a routine reference.'
Edit-Routine $other @{action='Paste';kind='Step';sourceId=$originalStep.stepId;position=1}

Edit-Routine $main @{action='Reorder';order=@($last,$containerPlacement,$first)}
Assert-That (((Read-Routine $main).routineItems.id -join ',') -eq "$last,$containerPlacement,$first") 'Reorder did not replace the sibling order.'
Edit-Routine $main @{action='Reorder';order=@($first)} 409
Edit-Routine $main @{action='Reorder';order=@($first,$first,$last)} 400
Edit-Routine $main @{action='Add';kind='Step';value='Wrong parent';position=1;parentContainerId=$copy.routineItems[0].containerId} 400
Edit-Routine $main @{action='RenameItem';itemId=2147483647;value='Wrong item'} 404
Edit-Routine $main @{action='Add';kind='Step';value=('x' * 76);position=1} 400
Edit-Routine $main @{action='Add';kind='Step';value=' ';position=1} 400
Edit-Routine $main @{action='Add';kind='Step';value='Bad position';position=99} 409

Edit-Routine $main @{action='Remove';parentContainerId=$container;itemId=$reference.id}
Assert-That ((Read-Routine $linked).routine.id -eq $linked) 'Removing a link deleted its routine.'
Edit-Routine $main @{action='Remove';itemId=$containerPlacement}
Assert-That ((Read-Routine $main).containerItems.Count -eq 0) 'Removing a container left owned descendants.'
Edit-Routine $main @{action='Add';kind='Step';value='After removal';position=2}
Assert-That (((Read-Routine $main).routineItems.position -join ',') -eq '1,2,3') 'Insertion did not compact deletion gaps.'

Edit-Routine $gym @{action='Add';kind='Step';value='Wrong type';position=1} 400
Edit-Routine $gym @{action='Add';kind='Exercise';value='Squat';weight=40;sets=3;restAfterSets=90;position=1}
Edit-Routine $gym @{action='Add';kind='Exercise';value='Warm up';weight=0;sets=1;restAfterSets=30;position=1}
$exercises = (Read-Routine $gym).gymItems
Assert-That ($exercises[0].exercise -eq 'Warm up' -and $exercises[1].exercise -eq 'Squat') 'Gym insertion did not shift positions.'
Edit-Routine $gym @{action='UpdateExercise';itemId=$exercises[1].id;value='Squat';weight=42.5;sets=4;restAfterSets=120}
Assert-That ((Read-Routine $gym).gymItems[1].weight -eq 42.5) 'Exercise update failed.'
Edit-Routine $gym @{action='Paste';kind='Exercise';sourceId=$exercises[1].id;position=2}
Edit-Routine $gym @{action='Add';kind='Exercise';value='Bad weight';weight=-1;sets=1;restAfterSets=0;position=1} 400
Edit-Routine $gym @{action='Add';kind='Exercise';value='Bad precision';weight=1.001;sets=1;restAfterSets=0;position=1} 400
Edit-Routine $gym @{action='Add';kind='Exercise';value='Bad sets';weight=0;sets=0;restAfterSets=0;position=1} 400
$exercises = (Read-Routine $gym).gymItems
Edit-Routine $gym @{action='Reorder';order=@($exercises[2].id,$exercises[0].id,$exercises[1].id)}
Edit-Routine $gym @{action='Remove';itemId=$exercises[0].id}
Assert-That ((Read-Routine $gym).gymItems.Count -eq 2) 'Exercise removal failed.'

$search = Invoke-RestMethod "$ApiUrl/api/routines?name=$suffix"
Assert-That ($search.totalCount -eq 4) 'Filtered search did not find the created routines.'
Write-Output "Passed $script:Checks checks. Main=$main Linked=$linked Destination=$other Gym=$gym"
