param([string]$ApiUrl='http://localhost:5288',[string]$MvcUrl='http://localhost:5038')
# Use an isolated disposable database; retain named browser fixtures.
$ErrorActionPreference='Stop';$script:Checks=0
function Check($condition,$message){if(-not $condition){throw $message};$script:Checks++}
function Call($path,$body=$null,$status=200){
    $args=@{Uri="$ApiUrl/api/$path";SkipHttpErrorCheck=$true}
    if($null-ne $body){$args.Method='Post';$args.ContentType='application/json';$args.Body=ConvertTo-Json -InputObject $body -Depth 30}
    $r=Invoke-WebRequest @args
    Check ($r.StatusCode-eq $status) "$path expected $status, got $($r.StatusCode): $($r.Content)"
    if($r.Content -and $status-in @(200,201)){ConvertFrom-Json $r.Content}
}
$context=Call 'entries/context';$today=$context.today;$suffix=[guid]::NewGuid().ToString('N').Substring(0,6)
function Day($n){([datetime]$today).AddDays($n).ToString('yyyy-MM-dd')}
function NewEntry($d){(Call 'entries' @{creationToken=[guid]::NewGuid();calendarVersion=$context.calendarVersion;definition=$d}).id}
function ReadEntry($id){Call "entries/${id}"}
function Act($v,$action,$date=$null){Call "entries/$($v.entry.id)/actions" @{action=$action;date=$date;expectedVersion=$v.entry.version;calendarVersion=$v.context.calendarVersion} 204}
foreach($unit in @('D','W','M','Y')){
    $d=@{type='T';title="Interval $unit $suffix";isRecurring=$true;isScheduled=$true;sameTimeEveryDay=$true;intervalEvery=2;intervalUnit=$unit;intervalStartDate=$today;items=@();times=@()}
    $id=NewEntry $d;$v=ReadEntry $id;Check ($v.entry.intervalUnit-eq $unit) 'Interval did not round-trip'
    $d.weekdayMask=127;Call 'entries' @{creationToken=[guid]::NewGuid();calendarVersion=$context.calendarVersion;definition=$d} 400
    if($unit-eq 'D'){
        $calendar=Call "entries/calendar?start=$today&end=$(Day 6)"
        Check ((@($calendar.items|Where-Object id -eq $id).date -join ',')-eq "$today,$(Day 2),$(Day 4),$(Day 6)") 'Daily interval expansion incorrect'
        Act $v 'HideOccurrence' $today
        $calendar=Call "entries/calendar?start=$today&end=$(Day 6)"
        Check (@($calendar.items|Where-Object {$_.id-eq $id -and $_.date-eq $today}).Count-eq 0) 'Hidden task still appears'
        Check (@($calendar.items|Where-Object id -eq $id).Count-eq 3) 'Hide removed other occurrences'
        $v=ReadEntry $id;Act $v 'RemoveSchedule';$v=ReadEntry $id
        Check (-not $v.entry.isScheduled -and $v.entry.intervalEvery-eq 2) 'Calendar removal deleted definition'
        $d.Remove('weekdayMask');Call "entries/$id" @{expectedVersion=$v.entry.version;calendarVersion=$v.context.calendarVersion;definition=$d}|Out-Null
    }
}
$todo=@{type='R';title="Reusable times $suffix";isRecurring=$true;isScheduled=$true;weekdayMask=127;sameTimeEveryDay=$false;times=@(0..6|ForEach-Object{@{weekday=$_;start=('0'+($_+1)+':00')}});items=@(@{id=[guid]::NewGuid();text='Test item'})}
$rid=NewEntry $todo;$v=ReadEntry $rid;Check ($v.entry.times.Count-eq 7) 'Reusable weekday times missing'
Act $v 'Complete' $today;$v=ReadEntry $rid;Act $v 'HideOccurrence' $today
$calendar=Call "entries/calendar?start=$today&end=$(Day 1)"
Check (@($calendar.items|Where-Object {$_.id-eq $rid -and $_.date-eq $today}).Count-eq 0) 'Completed reusable hide failed'
Check (@($calendar.items|Where-Object {$_.id-eq $rid -and $_.date-eq (Day 1)}).Count-eq 1) 'Reusable future occurrence lost'
$appointment=@{type='A';title="All-day event $suffix";date=$today;isRecurring=$false;isScheduled=$true;sameTimeEveryDay=$true;isAllDay=$true;items=@();times=@()}
$aid=NewEntry $appointment;$v=ReadEntry $aid;Check ($v.entry.isAllDay -and $null-eq $v.entry.time -and $v.isActive) 'All-day event state incorrect'
$appointment.time='09:00';Call 'entries' @{creationToken=[guid]::NewGuid();calendarVersion=$context.calendarVersion;definition=$appointment} 400
$appointment.Remove('time');$appointment.date=$null;$appointment.isRecurring=$true;$appointment.weekdayMask=127;$appointment.title="Repeating all-day $suffix"
$repeatId=NewEntry $appointment;$v=ReadEntry $repeatId;Act $v 'HideOccurrence' $today
$calendar=Call "entries/calendar?start=$today&end=$(Day 1)";Check (@($calendar.items|Where-Object id -eq $repeatId).Count-eq 1) 'Repeating event hide removed wrong dates'
$v=ReadEntry $repeatId;Act $v 'Delete';Call "entries/$repeatId" $null 404
$single=NewEntry @{type='S';title="Single placement $suffix";date=$today;isScheduled=$true}
$v=ReadEntry $single;Act $v 'Complete';$v=ReadEntry $single;Act $v 'HideOccurrence' $today;$v=ReadEntry $single
Check (-not $v.entry.isScheduled -and $v.isLocked) 'Single hide changed completed content'
$w=Call 'workouts' @{creationToken=[guid]::NewGuid();timeZoneId='Europe/London'};$log=Call "workouts/$($w.id)"
$all=Call 'workouts?page=1';Check (@($all.items|Where-Object id -eq $w.id).Count-eq 1) 'All workouts excludes an empty log'
Call "workouts/$($w.id)/delete" @{expectedVersion='AAAAAAAAAAA='} 409
Call "workouts/$($w.id)/delete" @{expectedVersion=$log.header.version}|Out-Null
Call "workouts/$($w.id)" $null 404
$html=Invoke-WebRequest "$MvcUrl/Workouts/Previous?mode=all"
Check ($html.Content.Contains('All previous workouts')) 'All-workouts option missing'
$w=Call 'workouts' @{creationToken=[guid]::NewGuid();timeZoneId='Europe/London'};$log=Call "workouts/$($w.id)"
$html=Invoke-WebRequest "$MvcUrl/Workouts/Log/$($w.id)" -SessionVariable browserSession
$token=[regex]::Match($html.Content,'name="__RequestVerificationToken" type="hidden" value="([^"]+)"').Groups[1].Value
Check ($token.Length-gt 0) 'Workout antiforgery token missing'
$body=@{expectedVersion=$log.header.version}|ConvertTo-Json
$response=Invoke-WebRequest "$MvcUrl/Workouts/Delete/$($w.id)" -Method Post -ContentType 'application/json' -Body $body -WebSession $browserSession -SkipHttpErrorCheck
Check ($response.StatusCode-eq 400) 'Workout deletion accepted a missing antiforgery token'
$response=Invoke-WebRequest "$MvcUrl/Workouts/Delete/$($w.id)" -Method Post -ContentType 'application/json' -Body $body -WebSession $browserSession -Headers @{RequestVerificationToken=$token}
Check (($response.Content|ConvertFrom-Json).deleted) 'MVC workout deletion failed'
Call "workouts/$($w.id)" $null 404
Write-Output "$script:Checks schedule-refinement checks passed. Browser event=$aid reusable=$rid"
