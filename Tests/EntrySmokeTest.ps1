param([string]$ApiUrl='http://localhost:5288',[string]$MvcUrl='http://localhost:5038')
# Run against a disposable database. Fixtures remain available for browser checks.
$ErrorActionPreference='Stop'; $script:Checks=0
function Check($condition,$message){if(-not $condition){throw $message};$script:Checks++}
function Call($path,$body=$null,$status=200){
    $args=@{Uri="$ApiUrl/api/$path";SkipHttpErrorCheck=$true}
    if($null-ne $body){$args.Method='Post';$args.ContentType='application/json';$args.Body=ConvertTo-Json -InputObject $body -Depth 30}
    $r=Invoke-WebRequest @args
    Check ($r.StatusCode-eq $status) "$path expected $status, got $($r.StatusCode): $($r.Content)"
    if($r.Content -and $status-in @(200,201)){ConvertFrom-Json $r.Content}
}
$context=Call 'entries/context'; $today=$context.today; $tomorrow=([datetime]$today).AddDays(1).ToString('yyyy-MM-dd'); $later=([datetime]$today).AddDays(2).ToString('yyyy-MM-dd')
$suffix=[guid]::NewGuid().ToString('N').Substring(0,6)
function Definition($type){@{type=$type;title="Validation $type $suffix";date=$(if($type-in @('S','O','A')){$today}else{$null});time=$(if($type-eq 'A'){'09:00'}else{$null});endTime=$(if($type-eq 'A'){'10:00'}else{$null});isRecurring=$type-in @('R','T');isScheduled=$type-ne 'P';weekdayMask=$(if($type-in @('R','T')){127}else{$null});dayKind=$null;weekdayMode=$null;sameTimeEveryDay=$true;items=@();times=@()}}
function New-Entry($d){Call 'entries' @{creationToken=[guid]::NewGuid().ToString();calendarVersion=$context.calendarVersion;definition=$d}}
function Read-Entry($id,$date='',$template=$false){Call "entries/${id}?date=$date&template=$($template.ToString().ToLowerInvariant())"}
function Act($v,$action,$date=$null,$item=$null,$selected=$null,$status=204){Call "entries/$($v.entry.id)/actions" @{action=$action;expectedVersion=$v.entry.version;calendarVersion=$v.context.calendarVersion;date=$date;itemId=$item;selected=$selected} $status}
function Save-Entry($v,$d,$status=200){Call "entries/$($v.entry.id)" @{expectedVersion=$v.entry.version;calendarVersion=$v.context.calendarVersion;definition=$d} $status}
function Items(){@(@{id=[guid]::NewGuid().ToString();text='First item'},@{id=[guid]::NewGuid().ToString();text='Second item'})}
$single=Definition 'S';$body=@{creationToken=[guid]::NewGuid().ToString();calendarVersion=$context.calendarVersion;definition=$single}
$s=(Call 'entries' $body).id;Check ((Call 'entries' $body).id-eq $s) 'Creation retry duplicated entry'
$v=Read-Entry $s;Act $v 'Complete';$v=Read-Entry $s;Check ($v.isLocked -and -not $v.isActive) 'Completed single not locked';Save-Entry $v $single 423
$list=Definition 'O';$list.items=Items;$o=(New-Entry $list).id;$v=Read-Entry $o
Act $v 'Check' $null $list.items[0].id $true;Act $v 'Check' $null $list.items[1].id $true 409
$v=Read-Entry $o;Check ($v.items[0].isChecked -and -not $v.items[1].isChecked) 'Checklist progress missing'
Act $v 'Check' $null $list.items[1].id $true 400
Act $v 'Check' $null $list.items[0].id $false;$v=Read-Entry $o;Check (-not $v.items[0].isChecked) 'Uncheck failed'
Act $v 'Complete';$v=Read-Entry $o;Check ($v.isLocked -and $v.items[0].isChecked -and $v.items[1].isChecked) 'List completion failed'
Act $v 'Check' $null $list.items[0].id $false 423
$permanent=Definition 'P';$permanent.items=Items;$p=(New-Entry $permanent).id
foreach($i in $permanent.items){$v=Read-Entry $p;Act $v 'Check' $null $i.id $true}
$v=Read-Entry $p;Check (-not $v.isActive -and -not $v.isLocked) 'Permanent list cannot reopen'
$permanent.items+=@{id=[guid]::NewGuid().ToString();text='New ambition'};Save-Entry $v $permanent|Out-Null
Check ((Read-Entry $p).isActive) 'New permanent item did not reactivate list'
$repeat=Definition 'R';$repeat.items=Items;$r=(New-Entry $repeat).id
$v=Read-Entry $r $today;Act $v 'Check' $today $repeat.items[0].id $true
$v=Read-Entry $r $tomorrow;Check (-not $v.items[0].isChecked) 'Progress leaked across dates';Act $v 'Check' $tomorrow $repeat.items[1].id $true
$v=Read-Entry $r $today;Check ($v.items[0].isChecked -and -not $v.items[1].isChecked) 'Future progress overwrote today'
Act $v 'Complete' $tomorrow;$v=Read-Entry $r $today;Check $v.isLocked 'Future completion did not lock prior occurrence'
$v=Read-Entry $r $tomorrow;Check $v.isLocked 'Completed repeat not locked'
$v=Read-Entry $r '' $true;$repeat.title="Revised template $suffix";$repeat.items[0].text='Revised future item';Save-Entry $v $repeat|Out-Null
$v=Read-Entry $r $tomorrow;Check ($v.items[0].text-eq 'First item' -and $v.entry.title-ne "Revised template $suffix") 'Template changed frozen completed occurrence'
$v=Read-Entry $r $later;Check ($v.items[0].text-eq 'Revised future item' -and -not $v.items[0].isChecked -and $v.isActive) 'Future template or reset missing'
Act $v 'Date' $later $null $false
Check (-not ((Call "entries/calendar?start=$later&end=$later").items.id-contains $r)) 'Date exclusion did not hide occurrence'
$v=Read-Entry $r '' $true;Act $v 'Date' $later $null $null
Check ((Read-Entry $r $later).isActive) 'Restoring rule did not restore occurrence'
$range=Call "entries?name=Revised%20template%20$suffix&start=$later&end=$later&active=true";Check ($range.totalCount-eq 1) 'Date filter failed future active occurrence'
$manual=Definition 'R';$manual.isScheduled=$false;$manual.weekdayMask=$null;$manual.items=Items;$m=(New-Entry $manual).id
$v=Read-Entry $m;Act $v 'Complete';$v=Read-Entry $m;Check $v.isLocked 'Unassigned completed reusable unlocked';Act $v 'Reuse';$v=Read-Entry $m;Check ($v.isActive -and -not $v.items[0].isChecked) 'Manual reuse failed'
Act $v 'Date' $later $null $true;$v=Read-Entry $m $later;Check $v.entry.isScheduled 'Manual date did not schedule list'
$calendar=Call "entries/calendar?start=$today&end=$later";Check ($calendar.items.id-contains $m -and $calendar.items.id-notcontains $p) 'Calendar missing manual date or includes permanent list'
$v=Read-Entry $m;Act $v 'RemoveSchedule';Check (-not (Read-Entry $m).entry.isScheduled) 'Removing schedule removed library or retained schedule'
$task=Definition 'T';$t=(New-Entry $task).id;$v=Read-Entry $t $today;Act $v 'Complete' $tomorrow
Check (-not (Read-Entry $t $today).isActive -and (Read-Entry $t $later).isActive) 'Task completion cutoff wrong'
$invalid=Definition 'T';$invalid.isRecurring=$false;Call 'entries' @{creationToken=[guid]::NewGuid();calendarVersion=$context.calendarVersion;definition=$invalid} 400
$appt=Definition 'A';$appt.time='00:00';$appt.endTime='00:01';$a=(New-Entry $appt).id
Check (-not (Read-Entry $a).isActive) 'Finished appointment remains active'
$v=Read-Entry $a;Act $v 'Complete' $today $null $null 400
$appt.endTime=$null;Save-Entry $v $appt 400
$appt.isRecurring=$true;$appt.date=$null;$appt.weekdayMask=127;$appt.sameTimeEveryDay=$false;$appt.time=$null
$appt.times=@(0..6|ForEach-Object{@{weekday=$_;start='12:00';end='13:30'}});Save-Entry $v $appt|Out-Null
$v=Read-Entry $a;Check ($v.entry.times.Count-eq 7) 'Weekday appointment times lost';Act $v 'Delete';Call "entries/$a" $null 404
$v=Read-Entry $t;Act $v 'Delete';Call "entries/$t" $null 404
$scope=Call 'entries?scope=schedulable&active=false';Check ($scope.items.type-notcontains 'P' -and $scope.items.type-notcontains 'T') 'Picker contains unsupported types'
$v=Read-Entry $p;$stale=@{action='Check';expectedVersion=$v.entry.version;calendarVersion=[Convert]::ToBase64String([byte[]]::new(8));itemId=$permanent.items[0].id;selected=$false}
Call "entries/$p/actions" $stale 409
Check ((Read-Entry $p).entry.version-eq $v.entry.version) 'Rejected calendar conflict changed the list'
$v=Read-Entry $r '' $true;$repeat.weekdayMask=1;Save-Entry $v $repeat|Out-Null
Check ((Read-Entry $r $tomorrow).isLocked) 'Changing weekdays removed the completed occurrence'
$invalid=Definition 'S';$invalid.date=([datetime]$today).AddDays(-1).ToString('yyyy-MM-dd');Call 'entries' @{creationToken=[guid]::NewGuid();calendarVersion=$context.calendarVersion;definition=$invalid} 400
for($n=0;$n-lt 11;$n++){$d=Definition 'S';$d.title="Page $suffix $n";New-Entry $d|Out-Null}
$page=Call "entries?name=Page%20$suffix&page=2";Check ($page.totalCount-eq 11 -and $page.items.Count-eq 1 -and $page.totalPages-eq 2) 'Pagination failed'
if($MvcUrl){
    foreach($path in @('/Todos/Create','/Todos/Search',"/Todos/Details/$p",'/Schedule')){$response=Invoke-WebRequest "$MvcUrl$path";Check ($response.StatusCode-eq 200) "MVC $path failed"}
    $response=Invoke-WebRequest "$MvcUrl/Entries/Action/$p" -Method Post -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck
    Check ($response.StatusCode-eq 400) 'Entry writes accepted a request without antiforgery protection'
}
$gym=(Call 'routines' @{name="Deletion gym $suffix";typeCode='Gym'} 201).id
$workout=(Call 'workouts' @{creationToken=[guid]::NewGuid();timeZoneId='Europe/London';sourceRoutineId=$gym}).id
$before=Call "routines/$gym";$delete=@{action='DeleteRoutine';expectedVersion=$before.version}
Call "routines/$gym/edits" @{action='RenameRoutine';expectedVersion=$before.version;value="Deletion gym renamed $suffix"} 204
Call "routines/$gym/edits" $delete 409
$delete.expectedVersion=(Call "routines/$gym").version;Call "routines/$gym/edits" $delete 204
Call "routines/$gym" $null 404
$kept=Call "workouts/$workout";Check ($null-eq $kept.header.linkedRoutineId -and $null-eq $kept.header.linkedRoutineName) 'Routine deletion did not keep and detach workout'
Write-Output "$script:Checks planning-entry checks passed. Browser fixtures: permanent=$p reusable=$r single=$s"

