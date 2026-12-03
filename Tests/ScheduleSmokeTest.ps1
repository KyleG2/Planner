param([string]$ApiUrl = 'http://localhost:5288', [string]$MvcUrl = 'http://localhost:5038')
# Use only an API configured for a disposable test database. Creates retained test
# routines and changes the singleton schedule settings; never target your real data.
$ErrorActionPreference = 'Stop'
$script:Checks = 0
function Assert-That($Condition, [string]$Message) { if (-not $Condition) { throw $Message }; $script:Checks++ }
$initial = Invoke-RestMethod "$ApiUrl/api/schedule"
$today = [datetime]::Parse($initial.today)
$monday = $today.AddDays((8 - [int]$today.DayOfWeek) % 7 + 7)
$script:Query = "year=$($monday.Year)&month=$($monday.Month)"
function Read-Schedule { Invoke-RestMethod "$ApiUrl/api/schedule?$script:Query" }
function Edit-Schedule([hashtable]$Edit, [int]$Status = 204) {
    if (-not $Edit.ContainsKey('expectedVersion')) { $Edit.expectedVersion = (Read-Schedule).settings.version }
    $response = Invoke-WebRequest "$ApiUrl/api/schedule/edits" -Method Post -ContentType 'application/json' -Body ($Edit | ConvertTo-Json -Depth 12) -SkipHttpErrorCheck
    Assert-That ($response.StatusCode -eq $Status) "$($Edit.action): expected $Status, got $($response.StatusCode): $($response.Content)"
}
function Date-Text([datetime]$Date) { $Date.ToString('yyyy-MM-dd') }
function Read-Day([datetime]$Date) { (Read-Schedule).days | Where-Object date -eq (Date-Text $Date) }
function Has-Routine($Day, [int]$Id) { @($Day.routines | Where-Object id -eq $Id).Count -eq 1 }
function New-Routine([string]$Name, [string]$Type = 'Regular') { (Invoke-RestMethod "$ApiUrl/api/routines" -Method Post -ContentType 'application/json' -Body (@{name=$Name;typeCode=$Type} | ConvertTo-Json)).id }
$suffix = [guid]::NewGuid().ToString('N').Substring(0,8)
$only = New-Routine "Schedule only $suffix"
$additional = New-Routine "Schedule additional $suffix"
$weekday = New-Routine "Schedule weekday $suffix" 'Gym'
$oneoff = New-Routine "Schedule one-off $suffix"

Edit-Schedule @{action='Settings';bankHolidaysAreDaysOff=$false;bankHolidayRegion='england-and-wales'}
Edit-Schedule @{action='WorkWeek';weekdayMask=15}
$dates = @(0..6 | ForEach-Object { @{date=(Date-Text $monday.AddDays($_));selected=$false} })
Edit-Schedule @{action='Days';kind='H';dates=$dates}
Edit-Schedule @{action='Days';kind='W';dates=@(0..6 | ForEach-Object { @{date=(Date-Text $monday.AddDays($_));selected=$null} })}
Assert-That ((Read-Day $monday).isWorkday -and -not (Read-Day $monday.AddDays(4)).isWorkday) 'Weekly work mask was not applied.'
Edit-Schedule @{action='Rule';routineId=$only;kind='W';weekdayMask=1;weekdayMode='O'}
Edit-Schedule @{action='Rule';routineId=$additional;kind='W';weekdayMask=32;weekdayMode='A'}
Edit-Schedule @{action='Rule';routineId=$weekday;weekdayMask=1}
Assert-That (Has-Routine (Read-Day $monday) $only) 'Only-on routine absent on working Monday.'
Assert-That (-not (Has-Routine (Read-Day $monday.AddDays(1)) $only)) 'Only-on rule included Tuesday.'
Assert-That ((Has-Routine (Read-Day $monday.AddDays(1)) $additional) -and (Has-Routine (Read-Day $monday.AddDays(5)) $additional)) 'Additional weekdays did not union with workdays.'
Edit-Schedule @{action='Days';kind='H';ranges=@(@{start=(Date-Text $monday);end=(Date-Text $monday.AddDays(1))},@{start=(Date-Text $monday.AddDays(1));end=(Date-Text $monday.AddDays(2))})}
Assert-That ((Read-Day $monday).isHoliday -and -not (Read-Day $monday).isWorkday) 'Holiday did not take precedence.'
Assert-That (-not (Has-Routine (Read-Day $monday) $only) -and (Has-Routine (Read-Day $monday) $weekday)) 'Holiday suppression or weekday-only logic failed.'
Assert-That ((Read-Day $monday.AddDays(2)).manualHoliday) 'Overlapping inclusive holiday ranges failed.'
$version = (Read-Schedule).settings.version
Edit-Schedule @{action='Days';kind='W';dates=@(@{date=(Date-Text $monday.AddDays(5));selected=$true},@{date=(Date-Text $monday);selected=$true})} 400
Assert-That ((Read-Schedule).settings.version -eq $version -and -not (Read-Day $monday.AddDays(5)).isWorkday) 'Conflicting date batch was not rolled back atomically.'
Edit-Schedule @{action='Days';kind='H';dates=@(@{date=(Date-Text $monday);selected=$false})}
Assert-That ((Read-Day $monday).isWorkday) 'Removing a holiday did not restore weekly work.'
Edit-Schedule @{action='Days';kind='W';dates=@(@{date=(Date-Text $monday);selected=$false})}
Assert-That (-not (Read-Day $monday).isWorkday) 'Explicit non-workday did not override weekly work.'
Edit-Schedule @{action='Days';kind='W';dates=@(@{date=(Date-Text $monday);selected=$null})}
Assert-That ((Read-Day $monday).isWorkday) 'Resetting a work exception did not restore weekly work.'
Edit-Schedule @{action='RoutineDates';routineId=$oneoff;dates=@(@{date=(Date-Text $monday);selected=$true})}
Assert-That ((Has-Routine (Read-Day $monday) $oneoff) -and -not (Has-Routine (Read-Day $monday.AddDays(1)) $oneoff)) 'One-off routine applied on the wrong dates.'
Edit-Schedule @{action='RoutineDates';routineId=$only;dates=@(@{date=(Date-Text $monday);selected=$false})}
Assert-That (-not (Has-Routine (Read-Day $monday) $only) -and (Read-Day $monday).excludedRoutines.id -contains $only) 'Exclusion did not override recurring rule.'
Edit-Schedule @{action='RoutineDates';routineId=$only;dates=@(@{date=(Date-Text $monday);selected=$null})}
Assert-That (Has-Routine (Read-Day $monday) $only) 'Automatic occurrence could not be restored.'
Edit-Schedule @{action='RoutineDates';routineId=$only;dates=@(@{date=(Date-Text $monday);selected=$true})}
Assert-That (@((Read-Day $monday).routines | Where-Object id -eq $only).Count -eq 1) 'An explicit date duplicated a recurring occurrence.'
Edit-Schedule @{action='RemoveRoutine';routineId=$only}
Assert-That (-not (Has-Routine (Read-Day $monday) $only) -and (Read-Schedule).managedRoutines.id -notcontains $only) 'Removing a schedule left a recurrence or date behind.'
Assert-That ((Invoke-WebRequest "$ApiUrl/api/routines/$only").StatusCode -eq 200) 'Removing the schedule deleted the routine itself.'
Edit-Schedule @{action='RoutineDates';routineId=$oneoff;dates=@(@{date=(Date-Text $monday);selected=$false})}
Assert-That ((Read-Schedule).managedRoutines.id -notcontains $oneoff) 'Removing last one-off left an orphaned managed routine.'

# Null values, unsupported rules and date boundaries are API errors, never 500s.
Edit-Schedule @{action='Rule';routineId=$only} 400
Edit-Schedule @{action='Rule';routineId=$only;kind='W';weekdayMask=1} 400
Edit-Schedule @{action='Rule';routineId=$only;weekdayMask=0} 400
Edit-Schedule @{action='Rule';routineId=$only;kind='Workdays'} 400
Edit-Schedule @{action='Days';kind='H';dates=$null} 400
Edit-Schedule @{action='Days';kind='H';dates=@($null)} 400
Edit-Schedule @{action='Days';kind='H';ranges=@(@{start=(Date-Text $monday);end=(Date-Text $monday.AddDays(-1))})} 400
Edit-Schedule @{action='Days';kind='H';dates=@(@{date=(Date-Text $today.AddDays(-1));selected=$true})} 400
$maxDate = [datetime]::Parse((Read-Schedule).maxDate)
Edit-Schedule @{action='Days';kind='H';dates=@(@{date=(Date-Text $maxDate.AddDays(1));selected=$true})} 400
Edit-Schedule @{action='Days';kind='H';dates=@(@{date=(Date-Text $maxDate);selected=$true})}
Edit-Schedule @{action='Rule';routineId=2147483647;kind='W'} 404
Edit-Schedule @{action='Settings';bankHolidaysAreDaysOff=$true;bankHolidayRegion='scotland'}
Edit-Schedule @{action='Settings';bankHolidaysAreDaysOff=$false;bankHolidayRegion='england-and-wales'}
Assert-That ((Read-Day $monday.AddDays(1)).manualHoliday) 'Settings changes removed a manual holiday.'

$shared = (Read-Schedule).settings.version
$client = [System.Net.Http.HttpClient]::new()
try {
    $requests = @(1,2 | ForEach-Object {
        $json = @{action='WorkWeek';weekdayMask=15;expectedVersion=$shared} | ConvertTo-Json
        $client.PostAsync("$ApiUrl/api/schedule/edits", [System.Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json'))
    })
    $responses = @($requests | ForEach-Object { $_.GetAwaiter().GetResult() })
    Assert-That ((@($responses | ForEach-Object { [int]$_.StatusCode } | Sort-Object) -join ',') -eq '204,409') 'Concurrent schedule edits both succeeded or both failed.'
    $responses | ForEach-Object { $_.Dispose() }
} finally { $client.Dispose() }

if ($MvcUrl) {
    foreach ($path in @('Schedule/Edit', 'Schedule/RefreshBankHolidays')) {
        $response = Invoke-WebRequest "$MvcUrl/$path" -Method Post -ContentType 'application/json' -Body '{}' -SkipHttpErrorCheck
        Assert-That ($response.StatusCode -eq 400) "$path accepted a missing antiforgery token."
    }
    foreach ($path in @('Schedule', "Schedule/Day?date=$(Date-Text $monday)", 'Settings')) {
        Assert-That ((Invoke-WebRequest "$MvcUrl/$path").StatusCode -eq 200) "$path did not render."
    }
}
Write-Output "Passed $script:Checks schedule integration checks. Test routines retained; test week starts $(Date-Text $monday)."
