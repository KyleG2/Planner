# Demo interface and local review, 2 December 2026

The sample planner, session lifecycle and visitor interface are implemented for local review.
The demo remains **disabled by default**. Nothing has been published, purchased or changed in
the personal planner database. Persisted SQL acceptance and Kyle's interactive review remain
release requirements.

## Workspace access

The source at `C:\CODING PROJECTS\MVC web app\Planner` is readable and writable in this Codex
workspace. Keep opening that folder, or its parent `MVC web app`, with workspace edits enabled.
No Windows folder-permission changes or source upload are needed. SQL access is a separate
permission and process boundary: working source access does not make LocalDB reachable here.

## Visitor experience

| Action or state | Behaviour |
| --- | --- |
| First visit | A Try Planner page explains the examples, privacy and time limits. **Try demo** creates a temporary planner without an account or password. An ordinary first visit does not show a false expiry notice. |
| While exploring | A session bar stays above the content, with **Restart demo...** and **End demo** outside the collapsible mobile navigation. An optional GitHub source link can be configured. |
| Restart | A confirmation page explains that changes will be discarded. **Keep exploring** cancels. Confirming prepares a fresh planner and opens it directly; no second start click is needed. |
| End | Revokes the session, signs the browser out and offers a fresh demo. A failed request is checked again before the page claims that ending succeeded. |
| Near expiry | A polite status message distinguishes inactivity from the absolute time limit. It does not move keyboard focus away from an editor. |
| Expired | One message region offers **Start a fresh demo**. End/Restart controls are hidden. Planner writes are never automatically replayed. |
| Temporary outage | The page asks the visitor to keep it open. Browser recovery data and the session cookie are preserved; polling can recover when the service returns. |
| Slow submission | Start, Restart and End buttons show progress and guard against double submission. Native POST forms also work without JavaScript. |

Default limits are **30 minutes without activity**, **2 hours maximum**, and **20 unpurged
visitor planners**. Real keyboard/pointer input and document navigation count as activity;
status polling does not keep an abandoned demo alive. Tabs in one browser share its session.
Separate browser profiles/private sessions get separate planners. Restart/end in another tab
causes the other tabs to open the new session or entry page and clear the old owner's drafts.

The entry page contains a short list of things to try. A full guided tutorial remains optional
future work, after Kyle reviews the basic experience.

## Current sample content

The server generates the `popular-v2` seed from the current date in Europe/London; it does not
copy a personal account or accept sample JSON from the browser.

| Area | Examples |
| --- | --- |
| Five reusable routines | Morning reset, Evening wind-down, Five-minute tidy, Sunday reset and Full-body strength. Morning/evening routines reuse the tidy routine. |
| Nine tasks, appointments and lists | Haircut booking, a birthday card, a daily walk, coffee with a friend, food shopping, weekly meal prep, a weekend walk checklist, a partially checked shopping list and weekend ideas. |
| Strength training | Five exercises and three completed workouts with illustrative progression, relative to the start date. |
| Cardio | An easy run and a lunchtime walk in recent history. |
| Habit tracking | Independent current/previous-month trackers, each with seven habits: water, pages read, bedtime, stretching, walking, workouts and reading 15+ pages. Automatic examples link to the task, workout history or numeric habit. |

History stays in the past and within its tracker month, including at month/year boundaries.
Today's bedtime and stretching cells remain available to fill in. Illustrative exercise numbers
are sample app data, not a prescribed training plan.

## Local preparation and launch

From a normal PowerShell window on this PC:

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
.\deploy\Prepare-DemoReview.ps1
```

This creates a **new** `Planner_Demo` LocalDB database, publishes the current schema and
initializes empty Identity tables. It refuses to replace an existing database. It needs local
SQL access, Visual Studio SSDT/MSBuild, SqlPackage, .NET 10 and sqlcmd. Tool paths and a local
SQL server name can be supplied as parameters. A partial failure retains the database for review.

If `Planner_Demo` was already prepared from the first implementation, update that demo only:

```powershell
.\deploy\Prepare-DemoReview.ps1 -UpdateExisting
```

The update checks for the existing demo schema and blocks possible data loss. It does not update
already-created visitors' sample content. Start/restart a demo to get the expanded examples.
Both the app and SQL provisioning require a database name ending in `_Demo` or `_DemoTest`.

In **each of two new PowerShell windows**, from the Planner directory, set:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Remove-Item Env:PLANNER_CONFIG_FILE -ErrorAction SilentlyContinue
$env:ConnectionStrings__PlannerDb = 'Server=(localdb)\MSSQLLocalDB;Database=Planner_Demo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
$env:ConnectionStrings__PlannerIdentity = $env:ConnectionStrings__PlannerDb
$env:PlannerDemo__Enabled = 'true'
$env:PlannerHosting__BehindTailscale = 'false'
$env:PlannerHosting__BehindReverseProxy = 'false'
$env:PlannerIdentity__KeyRingPath = Join-Path $env:LOCALAPPDATA 'Planner\DemoReviewKeys'
$env:PlannerApi__BaseUrl = 'http://localhost:5188'
```

First window:

```powershell
dotnet run --no-launch-profile --project .\Planner.Api\Planner.Api.csproj --urls http://localhost:5188
```

Second window:

```powershell
dotnet run --no-launch-profile --project '.\Planner App\Planner App.csproj' --urls http://localhost:5187
```

Open <http://localhost:5187/Demo>. Keep the normal planner closed during this local review:
localhost cookies are shared across ports. Demo/normal data-protection discriminators prevent
cross-authentication, but the browser would still replace the other app's cookie. These settings
affect only the new PowerShell processes; they do not edit normal configuration.

Optional, with the same values on both hosts: `PlannerDemo__IdleMinutes`,
`PlannerDemo__LifetimeMinutes`, `PlannerDemo__MaximumSessions`, `PlannerDemo__TimeZoneId` and
`PlannerDemo__SourceUrl`. Set SourceUrl to the actual HTTPS github.com repository address to
show the source link; otherwise it stays hidden. Use shorter limits only in the separate local
review deployment when checking expiry manually.

## Verification completed here

| Check | Result and scope |
| --- | --- |
| Full solution, including SQL schema model | Build passed with Visual Studio MSBuild. |
| Demo samples and real MVC/API HTTP flow | **318 checks passed**: date/time-zone cases, protected cookies, antiforgery, distinct identities, concurrent retry handling, idle/absolute expiry, end/restart, stale-cookie replay, lost acknowledgements and simulated failures. The persistent session store is replaced with a controlled fake. |
| New Chrome demo interface checks | **56 passed** at 1440/768/390/320px: entry, native forms, progress, duplicate-submit guard, keyboard focus, mobile controls, restart/cancel, owner draft clearing, outages and expiry. Uses real rendered Razor/CSS/JS with intercepted synthetic responses. |
| Existing Chrome UI regression checks | **162 passed** across to-dos, help, drafts, conflicts, habit history and workout removal. |
| Existing plan/account checks | **67 passed**, plus **4 claim-derived owner checks**. |
| Production configuration checks | **28 passed**. Linux file permissions still require rehearsal on Ubuntu. |
| Browser activity, account storage, cardio recovery and workout rest | **15 Node tests passed**, including delayed responses after confirmed expiry. |
| SQL persistence acceptance | Executable builds; **not run**. This workspace cannot reach the PC's LocalDB/named-pipe endpoint, and no accessible local TCP SQL endpoint was found. |
| Second browser and physical phone | Edge's automation transport timed out before page testing. Actual phone and second-browser interactive review remain pending. Emulated phone widths are not a physical-device check. |

Desktop/mobile entry and session-bar renders were also inspected visually. These are internal
verification artifacts; the portfolio experience remains the interactive application.

The subsequent portfolio preparation pins `System.Security.Cryptography.Pkcs` to patched
9.0.21. See [the current repository review](Repository-review-2026-12-02.md) for renewed build,
package and test results. Public-release readiness still requires the SQL/Ubuntu/device gates.

### Run the persisted checks

From a normal PowerShell session with working local SQL access:

```powershell
.\deploy\Test-DemoReview.ps1
```

This creates a new timestamped `*_DemoTest` database, runs acceptance and retains its synthetic
fixtures for inspection. It never restores a personal backup, overwrites an existing database
or opens a public endpoint. Use `-Server 'localhost'` if using the local default SQL instance
instead of LocalDB; optional MSBuild/SqlPackage paths are also supported.

The SQL harness exercises real competing starts, idempotent retry, visitor RLS isolation,
restart at capacity, failed-seed rollback preserving the old planner, failed-cleanup rollback,
cleanup coverage of every owner-scoped table, survival of another visitor and a normal-owner
sentinel, late-write rejection, idle/absolute expiry and restricted-runtime-role provisioning.
It deliberately injects faults only into the fresh acceptance database. A failed run stops with
that database retained for investigation. Do not point it at the review or personal database.

### Rerun the other checks

```powershell
dotnet run --project .\Tests\DemoSessions\DemoSessions.csproj
node --test .\Tests\DemoActivity.test.cjs .\Tests\BrowserAccountMarker.test.cjs .\Tests\CardioRecovery.test.cjs .\Tests\WorkoutRest.test.cjs
dotnet run --project .\Tests\DemoBrowser\DemoBrowser.csproj -- .\tmp\demo-interface-review
node .\Tests\DemoBrowser\verify.cjs .\tmp\demo-interface-review 'C:\Program Files\Google\Chrome\Application\chrome.exe'
```

## Kyle's interactive review

1. Start a demo, check off a task, edit a routine using its pencil and log a habit. Refresh and
   confirm the changes persist within that session.
2. Open another browser/private session. Confirm it starts with its own examples and does not
   see the first visitor's edits.
3. Open Restart, cancel, then confirm. Confirm cancellation keeps edits and restart restores
   fresh examples. Check another open tab follows the restart correctly.
4. End the demo. Confirm the entry page appears and old tabs cannot continue saving.
5. Check the warning/expired messages and a brief network outage. Reconnecting must not replay
   changes automatically. Local reduced time limits make expiry easier to review.
6. Review touch navigation and the session bar on a phone once a private preview address for
   this separate demo is configured. No public binding or firewall change was made here.

The remaining release work is persisted SQL acceptance, interactive/device review, dependency
updates and Ubuntu deployment/permission rehearsal, followed by Kyle's explicit publication
approval. The chosen domain is **kylesplanner.co.uk**. The existing OVH setup and GBP 20/month
budget are covered in [the separate public hosting plan](Public-demo-hosting.md).
