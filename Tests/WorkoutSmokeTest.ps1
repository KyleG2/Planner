param([string]$ApiUrl='http://localhost:5288', [string]$MvcUrl='http://localhost:5038')
# PowerShell 7. Use a disposable database: fixtures are retained for browser checks.
$ErrorActionPreference='Stop'
$script:Checks=0
function Assert-That($Condition,[string]$Message) { if(-not $Condition){throw $Message}; $script:Checks++ }
function Call([string]$Path,$Body=$null,[int]$Status=200) {
    $arguments=@{Uri="$ApiUrl/api/$Path";SkipHttpErrorCheck=$true}
    if($null-ne $Body){$arguments.Method='Post';$arguments.ContentType='application/json';$arguments.Body=ConvertTo-Json -InputObject $Body -Depth 20}
    $response=Invoke-WebRequest @arguments
    Assert-That ($response.StatusCode-eq $Status) "$Path expected $Status, got $($response.StatusCode): $($response.Content)"
    if($response.Content -and $Status-in @(200,201)){ConvertFrom-Json $response.Content}
}
function Read-Workout([int]$Id){Call "workouts/$Id"}
function New-Workout($Source=@{}) { $body=@{creationToken=[guid]::NewGuid().ToString();timeZoneId='Europe/London'};foreach($key in $Source.Keys){$body[$key]=$Source[$key]}; Call 'workouts' $body }
function Entry([int]$ExerciseId,$Reps=@(10),$Weights=@(25),[bool]$Dropsets=$false){
    @{id=[guid]::NewGuid().ToString();exerciseId=$ExerciseId;allowDropsets=$Dropsets;sets=@(for($n=0;$n-lt $Reps.Count;$n++){@{reps=$Reps[$n];weight=$Weights[[Math]::Min($n,$Weights.Count-1)]}})}
}
function Save-Body($Workout,$Items){@{expectedVersion=$Workout.header.version;title=$Workout.header.title;linkedRoutineId=$Workout.header.linkedRoutineId;startedTime=$Workout.startedTime;finishedTime=$Workout.finishedTime;finalize=$false;items=@($Items)}}
$suffix=[guid]::NewGuid().ToString('N').Substring(0,8)
$exercise=(Call 'workouts/exercises' @{name="Press $suffix"}).id
$second=(Call 'workouts/exercises' @{name="Row $suffix"}).id
Assert-That ((Call 'workouts/exercises' @{name="  PRESS $suffix  "}).id-eq $exercise) 'Exercise names were not deduplicated.'
Call 'workouts/exercises' @{name=' '} 400
$gym=(Call 'routines' @{name="Workout gym $suffix";typeCode='Gym'} 201).id
$regular=(Call 'routines' @{name="Workout regular $suffix";typeCode='Regular'} 201).id
$routine=Call "routines/$gym"
Call "routines/$gym/edits" @{expectedVersion=$routine.version;action='Add';kind='Exercise';value="Press $suffix";weight=30;sets=7;restAfterSets=90;position=1} 204
$original=Call "routines/$gym"
$createBody=@{creationToken=[guid]::NewGuid().ToString();timeZoneId='Europe/London';sourceRoutineId=$gym}
$created=Call 'workouts' $createBody
Assert-That $created.templateCapped 'Routine exceeding five sets did not report the cap.'
Assert-That ((Call 'workouts' $createBody).id-eq $created.id) 'Retry created a second workout.'
$workout=Read-Workout $created.id
Assert-That ($workout.header.linkedRoutineId-eq $gym -and $workout.items.Count-eq 1 -and $workout.items[0].setCount-eq 5) 'Gym template or association incorrect.'
Assert-That (($workout.items[0].sets.reps|Measure-Object -Sum).Sum-eq 0) 'Planned reps recorded as completed.'
Assert-That ($workout.items[0].exerciseId-eq $exercise) 'Gym and workout exercises use different identities.'
Call 'workouts' @{creationToken=[guid]::NewGuid().ToString();timeZoneId='Europe/London';sourceRoutineId=$gym;sourceWorkoutId=$created.id} 400
Call 'workouts' @{creationToken=[guid]::NewGuid().ToString();timeZoneId='invalid';sourceRoutineId=$gym} 400
Call 'workouts' @{creationToken=[guid]::NewGuid().ToString();timeZoneId='Europe/London';sourceRoutineId=$regular} 404
$items=@((Entry $exercise @(10,$null,8,0,$null) @(40,35,30,25,20) $true),(Entry $second @($null,0) @(20)),(Entry $exercise @(5) @(10)))
$body=Save-Body $workout $items
$saved=Call "workouts/$($created.id)" $body
$draft=Read-Workout $created.id
Assert-That ($draft.items.Count-eq 3 -and $draft.items[0].sets.Count-eq 5) 'Autosave removed unfinished exercises or sets.'
Assert-That ($draft.items[0].sets[1].reps-eq 0) 'Missing reps did not default to zero.'
Call "workouts/$($created.id)" $body 409
Assert-That ((Read-Workout $created.id).header.version-eq $saved.version) 'Rejected stale save changed data.'
$body=Save-Body $draft $items
$body.finalize=$true; $body.finishedTime=$draft.startedTime
Call "workouts/$($created.id)" $body | Out-Null
$finished=Read-Workout $created.id
Assert-That ($finished.header.isFinalized -and $finished.items.Count-eq 2) 'Finish did not remove unperformed exercise.'
Assert-That ($finished.items[0].sets.Count-eq 3 -and ($finished.items[0].sets.reps-join ',')-eq '10,0,8') 'Finish did not trim only trailing zeros.'
Assert-That ($finished.items[1].exerciseId-eq $exercise) 'Repeated exercise entry was lost.'
Assert-That ((Call "routines/$gym").version-eq $original.version) 'Logging changed the source routine.'
$copy=New-Workout @{sourceWorkoutId=$created.id}
$copied=Read-Workout $copy.id
Assert-That ($copied.items.Count-eq 2 -and $copied.items[0].allowDropsets -and ($copied.items[0].sets.weight-join ',')-eq '40,35,30') 'Previous workout template lost exercises or weights.'
Assert-That (($copied.items.sets.reps|Measure-Object -Sum).Sum-eq 0 -and $copied.items[0].id-ne $finished.items[0].id) 'Copy reused completed reps or item IDs.'
$invalidItems=@(
    @((Entry $exercise @(101))), @((Entry $exercise @(-1))), @((Entry $exercise @(1) @(-1))),
    @((Entry $exercise @(1) @(1.001))), @((Entry $exercise @(1,2) @(10,20))),
    @((Entry $exercise @(1,2,3,4,5,6))), @((Entry 2147483647 @(1)))
)
foreach($invalid in $invalidItems){Call "workouts/$($copy.id)" (Save-Body $copied $invalid) 400}
$empty=New-Workout
Assert-That ((Read-Workout $empty.id).items.Count-eq 0) 'Blank workout was not empty.'
$copyBody=Save-Body $copied @((Entry $second @(12,11) @(22.5)))
$copyBody.linkedRoutineId=$regular
Call "workouts/$($copy.id)" $copyBody 404
$copyBody.linkedRoutineId=$gym
Call "workouts/$($copy.id)" $copyBody|Out-Null
# Same-version competing saves must produce exactly one success.
$concurrent=Read-Workout $copy.id
$copyBody=Save-Body $concurrent @((Entry $second @(12,11) @(22.5)))
$client=[Net.Http.HttpClient]::new()
try {
    $jobs=@(1,2|ForEach-Object{$client.PostAsync("$ApiUrl/api/workouts/$($copy.id)",[Net.Http.StringContent]::new(($copyBody|ConvertTo-Json -Depth 20),[Text.Encoding]::UTF8,'application/json'))})
    $responses=@($jobs|ForEach-Object{$_.GetAwaiter().GetResult()})
    Assert-That ((@($responses|ForEach-Object{[int]$_.StatusCode}|Sort-Object)-join ',')-eq '200,409') 'Concurrent saves did not enforce version checks.'
    $responses|ForEach-Object{$_.Dispose()}
}finally{$client.Dispose()}
# Build more than a page of progress and include an exercise absent from some workouts.
for($n=0;$n-lt 10;$n++){
    $next=New-Workout
    $data=Read-Workout $next.id
    $body=Save-Body $data @((Entry $exercise @((10+$n),8) @(30)))
    $body.title="Progress $suffix $n"; $body.linkedRoutineId=$gym
    Call "workouts/$($next.id)" $body|Out-Null
}
$history=Call "workouts/history?exerciseIds=$exercise&exerciseIds=$second"
Assert-That ($history.totalCount-eq 12 -and $history.pageNumber-eq 2 -and $history.workouts.Count-eq 2) 'History did not open the latest page.'
$first=Call "workouts/history?exerciseIds=$exercise&exerciseIds=$second&page=1"
Assert-That ($first.workouts[0].workout.id-eq $created.id -and $first.workouts[0].items.Count-eq 2) 'Oldest workout or repeated exercise missing from history.'
Assert-That ($first.workouts[1].items.Count-eq 1 -and $first.workouts[1].items[0].exerciseId-eq $second) 'History inserted an exercise that was not performed.'
Assert-That ((Call "workouts/history?routineId=$gym").totalCount-eq 12) 'Linked routine history does not match.'
Call 'workouts/history' $null 400
Call "workouts/history?exerciseIds=$exercise&routineId=$gym" $null 400
Call "workouts/history?exerciseIds=$exercise&page=0" $null 400
if($MvcUrl){
    foreach($path in @('Log','Previous',"Log/$($created.id)")){Assert-That ((Invoke-WebRequest "$MvcUrl/Workouts/$path").StatusCode-eq 200) 'Workout page failed.'}
    foreach($path in @('Start','CreateExercise',"Save/$($created.id)")){
        Assert-That ((Invoke-WebRequest "$MvcUrl/Workouts/$path" -Method Post -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck).StatusCode-eq 400) 'Workout write allowed without antiforgery protection.'
    }
}
Write-Output "Passed $script:Checks workout HTTP checks. Gym=$gym, log=$($created.id), draft=$($copy.id), exercises=$exercise,$second."


