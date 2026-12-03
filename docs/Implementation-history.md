> Historical implementation notes, preserved from the previous README on 2 December 2026.
> These notes span older versions and acceptance states. Use the current root README and
> deployment/review guides for current instructions. Older relative links retain their original
> README context.

## Portfolio demo in development

Start with the [current demo interface and local review guide](docs/Demo-samples-and-lifecycle-2026-12-02.md)
for Try demo, Restart/End, expanded sample planners, expiry/outage behaviour and verification
results. It includes an isolated SQL acceptance runner and the checks still needed before release.
The [hosting plan](docs/Public-demo-hosting.md) covers the existing OVH server and chosen domain,
**kylesplanner.co.uk**. The demo remains disabled by default and unpublished.

The [stage-one architecture review](docs/Demo-stage-one-2026-12-02.md) records the original
authentication, ownership and deployment findings. Its initial samples, reset flow and hosting
shortlist are historical; use the current guides above for review.

## Developer onboarding

Start with the [developer onboarding guide](docs/Developer-Onboarding.md) for the
runtime and project-reference diagrams, a routine-edit walkthrough, file and
feature maps, debugging entry points, and current test-fixture limitations.
The companion [illustrated HTML guide](docs/Developer-Onboarding.html) renders
the diagrams without an external service.

## Planning upgrade and final active batch

The [19 November implementation/acceptance notes](docs/Final-active-batch-2026-11-19.md) cover API-owned login, inline timing, appointment move/copy, permanent-list links and retained daily history. This source requires PlannerDb/Scripts/UpgradePlanHistory.ps1 before feature use. Rehearse on a restored test copy and verify persistence; live SQL acceptance remains outstanding.

## Latest UI refinements

For the new Print actions, rectangular cards and optional front/back pairing, see [printing and the first physical test](docs/Printing-implementation-2026-11-24.md).

Start with [current behaviour and open proposals, reviewed 19 November](docs/Current-behaviour-2026-11-19.md) for saving, habit setup, authentication and printing status. The [11 October review notes](docs/UI-refinements-2026-10-11.md) remain a dated implementation record.

## Android and private Linux deployment

Follow [the step-by-step deployment guide](deploy/README.md) to build a release, move the existing account-owned database to a dedicated Ubuntu VPS, connect privately with Tailscale, and configure encrypted off-server backups and updates. The package supplies separate website/API services, protected shared login keys and verified TLS to the API/database. A first Linux rehearsal and phone acceptance check are required before relying on the deployment.

Small screens have a collapsible navigation bar, touch controls and a habit **Day view** alongside the monthly grid. Android can add Planner to its home screen. It remains an online app; private pages are not cached for offline use.

## Accounts, habit tracking and cardio

The app now uses ASP.NET Core Identity and private per-account planning data. Before running against your normal LocalDB database, follow [the account setup guide](ACCOUNT-SETUP.md). It includes a verified-backup upgrade script, local password prompts, additional-account commands and the security/deployment explanation.

Habit Tracking uses one monthly tracker, three habit types, automatic conditions and a five-day correction window. Empty months offer a previous-month setup or a fresh set of habits; existing templates remain archived import sources. Workouts supports strength and cardio logging/history. Schedule event cards can explicitly record attendance.

The new code has been tested against a separate database clone. The live database is not automatically upgraded by starting the app; the setup script makes the migration explicit and preserves your initial ownership.

# Planner

An ASP.NET Core MVC app backed by a separate HTTP API, business layer and SQL
Server stored procedures. Search is the routine library; leave the filters empty
to browse every routine, ten per page.

## Schedule and workout refinements

- Month-page **Manage** controls remove every calendar occurrence. Saved routines
  and to-dos remain in their libraries; repeating tasks/events retain their
  definitions and can be scheduled again from Edit. A one-off appointment is
  deleted, since it has no separate library entry.
- Day-page **Manage** controls hide that date only for recurring entries and
  saved routines/to-dos. One-off appointments are deleted after confirmation.
  Appointments and recurring tasks also have a permanent Delete button in Edit.
  Routine details offer Delete Routine in the top-right menu in both modes.
- Reusable schedule editors offer weekday/category rules or intervals of
  1-999 days, weeks, months or years from a chosen start date. Interval rules
  require the [repeat-pattern upgrade](docs/Repeat-pattern-upgrade-2026-11-19.md);
  K083 awaits real database persistence verification.
  Monthly/yearly repeats keep their original anchor and clamp to the last valid
  day in shorter months; 31 January repeats on 28 February and then 31 March.
  Explicit individual-date additions and exclusions still take precedence.
- Reusable lists support separate times for each weekday. All-day appointments
  hide time fields and become inactive at the following midnight in Europe/London.
- The four schedule item types use distinct colours and full-width, clickable
  day cards. Edit/remove controls remain visible in managers. Save notifications
  can be dismissed and disappear automatically after five seconds.
- Navbar dropdowns open by clicking; Settings is the cog at the right.
- Workout logs always offer Delete Workout, including after their 24-hour edit
  lock. Deletion uses the displayed version to reject stale requests, and removes
  only that workout and its sets. **All previous workouts** includes unfinished
  and empty logs, newest first; exercise comparisons keep their existing order.

Run `PlannerDb/Scripts/UpgradePlanningEntries.ps1` for existing databases. It is
repeatable and adds interval/all-day columns, updates schedule procedures, and
installs workout deletion. `Tests/ScheduleRefinementsSmokeTest.ps1` and
`PlannerDb/Tests/ScheduleRefinementsSmokeTest.sql` exercise the new behaviour
against a disposable database; `Tests/EntryRules` covers calendar boundaries.
`PlannerDb/Tests/ComparePlanningUpgrade.ps1` compares existing table counts and
checksums before and after migration, including to-dos and appointment data.

## To-dos, tasks and appointments

- **To-dos → Create** offers three starting choices: One-off (then a single task
  or a list), Reusable list, and Permanent list. Saving offers links to make
  another or open the scheduled day/list.
- **To-dos → Search** shows ten entries per page, newest modified first by default;
  the sort selector also offers name order and retains that choice through paging. Active
  is selected initially. Name, type and single-date/date-range filters apply
  when Search is pressed. The filter panel can be collapsed.
- The pencil opens list editing. Existing list items and structural fields use
  autosave; closing edit mode waits for those writes. Standalone Rename uses
  Save/Enter and Cancel/Escape. Creation and scheduling dialogs save explicitly.
  Checkmarks save individually outside edit mode. Checking the last unfinished
  item opens the same confirmation as Complete this list.
- Completed one-off tasks/lists are locked. Permanent lists remain editable:
  adding an unfinished item or unticking an item makes them active again.
- A reusable list may use workdays/holidays, weekdays, or both. **Only on** means
  both conditions must match; **In addition to** means either condition matches.
  Holidays take priority over workdays, just as for routines. An unassigned
  reusable list can be restarted with **Start a fresh list**.
- Scheduled reusable lists have separate progress for each date. Reaching a
  newer occurrence makes previous occurrences inactive. Completing a future
  occurrence also makes preceding occurrences inactive. Completed occurrences
  lock, while **Edit template for future lists** stays available. The latest
  completed checklist keeps its title, items and date even if the template
  changes; older inactive occurrences do not retain detailed checkmarks.
- **Schedule → Manage to-dos** assigns existing lists or removes their schedule
  without deleting the original. Reusable lists also support individual dates.
  Permanent lists are excluded. Opening a day links to the corresponding
  to-do occurrence and shows its active/completed state.
  Individual date changes can be restored to the repeating rule in the
  management editor.
- **Recurring tasks** always repeat and can have optional times, either shared
  or different for each weekday. Their previous occurrence stays active until
  the next scheduled start, or until the user confirms completion of it or a
  later occurrence.
- **Appointments & events** supports one-off and recurring entries, location,
  attendees, and start/end times or an all-day option. An end before the start means the
  next day. Entries become inactive at their end time; open calendars refresh
  every minute. Per-weekday timing is available for repeating entries. Editing
  or deleting appointments/tasks is done in their management modal.
- Planning dates and times use Europe/London, consistently with the existing
  schedule. Date selection ends at the last day of the month 24 months ahead.
  Spring clock-gap appointment times move forward one hour; ambiguous autumn
  times use standard time.
- **Delete Routine** in the routine's top-right menu asks for confirmation,
  then atomically removes its owned content, incoming references and schedule.
  Referenced routines survive. Logged workouts survive with their routine link
  cleared, including logs past their editing deadline. Workouts navigation now
  opens by clicking, as does To-dos; both support keyboard navigation.

### Planning storage and verification

`PlannerEntries` stores definitions for all six types. `PlannerEntryItems`
stores ordered checklist items; `PlannerEntryTimes` stores weekday times;
`PlannerEntryDates` stores explicit date exceptions. `PlannerEntryProgress`
stores only checked items for individual reusable-list occurrences, and old
progress is pruned when read. No rows are generated for ordinary future dates.
A single completion cutoff and the latest completed checklist snapshot provide
locking without accumulating permanent occurrence records.

The MVC entry client calls the API service, which validates definitions and
uses three stored procedures: `GetPlannerData`, `SavePlannerEntry`, and
`ApplyPlannerEntryAction`. Writes check both entry and calendar versions inside
the shared transaction lock. Conflicting or uncertain saves ask for a reload
instead of overwriting newer data. Creation tokens prevent duplicate retries.

```powershell
dotnet run --project ./Tests/EntryRules/EntryRules.csproj
./Tests/EntrySmokeTest.ps1 -ApiUrl http://localhost:5288 -MvcUrl http://localhost:5038
sqlcmd -S '(localdb)\PlannerEditorValidation' -d PlannerEntriesTests -E -b -i ./PlannerDb/Tests/PlanningEntriesSmokeTest.sql
```

Use a disposable database for integration tests. They cover completion locks,
independent current/future progress, template preservation, permanent-list
reactivation, sparse date overrides, timing, pagination, concurrency versions,
antiforgery, routine deletion and retained workouts. SQL tests also cover nested
ownership deletion, schedule invalidation, progress pruning and application-role
access. Browser checks exercise creation, calendar links, completion confirmation,
management dialogs and narrow-screen layouts.

## Run locally

1. For a new database, publish `PlannerDb/PlannerDb.sqlproj` using Visual Studio's
   SQL project **Publish** action. For an existing database, run the upgrade
   scripts below first: they preserve existing exercise names while migrating
   them into the shared exercise catalogue.
2. Set `ConnectionStrings:PlannerDb` in the API's development configuration to
   your database. The checked-in default is `(localdb)\MSSQLLocalDB`, database
   `PlannerDb`. The MVC app uses `PlannerApi:BaseUrl` for planning operations.
   Both MVC and API access account storage through Identity and EF Core, using
   `ConnectionStrings:PlannerIdentity` or falling back to `PlannerDb`.
3. Run both projects from this directory in separate terminals:

   ```powershell
   dotnet run --project Planner.Api --launch-profile http
   dotnet run --project 'Planner App' --launch-profile http
   ```

4. Open `http://localhost:5035`. The API listens on port 5280 by default.

Upgrade an existing database before running the new app. If the routine editor
and schedule already work, run `UpgradePlanningEntries.ps1`:

```powershell
./PlannerDb/Scripts/UpgradePlanningEntries.ps1 -Server '(localdb)\MSSQLLocalDB' -Database PlannerDb
```

The script uses Windows authentication and `sqlcmd`. It first runs the workout migration, then creates the to-do, task and appointment objects in a separate transaction. The workout migration converts gym exercise
names to catalogue IDs, creates workout objects and replaces the affected
procedures in one transaction. Existing routine content, positions, weights,
sets and rest times are preserved. The script is repeatable. Run it **before**
publishing the SQL project over an older database; publishing alone cannot
backfill the new required `GymRoutineItems.ExerciseId` column.

For an installation predating the routine editor or schedule, first run
`UpgradeRoutineEditor.ps1` followed by `UpgradeSchedule.ps1`. The editor upgrade
invokes the workout migration first because the editor shares the exercise
catalogue. Each migration is transactional and can be rerun after an interruption.
Then run `UpgradePlanningEntries.ps1`. Restart both application projects after upgrading.

## Using the editor

- Create a Regular or Gym routine from Home, Search, or the navigation menu.
  New routines open in edit mode. A routine's type stays fixed.
- Click the pencil on a details page to edit. Inline text requires Enter;
  new items require their dialog's Save. Existing exercise prescriptions use
  autosave. The floppy-disk button commits active text and returns to view mode.
- Double-click a routine title, container name or step text to edit it. Enter
  saves; Escape cancels. Keyboard users can focus the text and press F2.
- The routine's top-right menu adds items even when it is empty. Item menus
  appear on hover or keyboard focus; touch devices keep their buttons visible.
  Add submenus open on hover, click, or the right-arrow key.
- Add Above/Below inserts among that item's siblings. Add Item to a container
  appends inside it. The routine picker searches in a modal, retaining the
  destination until a routine is chosen or the dialog is cancelled.
- Gym-routine Reorder stages the sibling order until Save order. Regular
  routines use Times & order: ordering commands apply immediately after conflict
  confirmation where required; each planned-time change uses Save time/Enter.
- Copy stores an item identity in this browser tab. Paste copies the source as
  it exists at paste time. It clears the clipboard only after a successful save.
  Container copies get independent containers and steps; routine references
  remain links. Copying persists across routine navigation in the same tab.
- Paste Item on an item menu inserts below that item. The routine menu pastes
  at the bottom. An Add submenu also offers Paste Item, allowing an exact
  insertion point or pasting inside an empty container.
- Removing a container removes its owned descendants. Removing a routine card
  only removes the reference. Both use a confirmation dialog.
- Back follows the referring routine or the search page, preserving search
  filters and pagination. Navigation trails and collapsed filters are stored
  per browser tab, with ordinary local return links as a fallback.

The existing database limits remain: routine/exercise names have 150 characters;
container names and steps have 75. Each parent may reference a given routine
only once. Circular routine references and copying a container inside itself
or a descendant are rejected. Gym routines contain exercises, with kilograms,
sets and rest in seconds; they can be referenced from Regular routines.

## How the layers connect

| Layer | Main editor entry point | Responsibility |
| --- | --- | --- |
| MVC | `Planner App/Controllers/RoutinesController.cs` | Pages, antiforgery checks, API calls and refreshed HTML partials |
| Browser | `Planner App/wwwroot/js/routine-editor.js` | Menus, dialogs, inline editing and per-tab clipboard |
| API | `Planner.Api/Controllers/RoutinesController.cs` | HTTP contracts and routing |
| Business | `Planner.Business/Services/RoutineService.Editing.cs` | Validate text, commands, types, IDs and numeric values |
| Data access | `Planner.DataAccess/Repositories/RoutineEditorRepository.cs` | Typed SQL parameters and table-valued sibling orders |
| Database | `PlannerDb/Stored Procedures/Routines/ApplyRoutineEdit.sql` | One atomic command under the existing graph lock |

An edit passes the routine's rowversion back to SQL. The procedure checks it
under the graph lock, verifies the item's parent belongs to that routine, then
calls the existing content and reorder procedures. Stale pages receive HTTP 409
and must reload. This uses rowversion because `ModifiedOn` has only second-level
precision and cannot reliably detect consecutive edits.

Inserts use a 1-based ordinal in the displayed sibling list. Existing items are
compacted to positions 1..N with one slot left vacant; creation/copy then fills
the slot. The existing reorder procedures use temporary positions to avoid
unique-index collisions. Both operations share a transaction, so a rejected
reference or copy leaves no shifted rows or partial content.

`GetRoutineById` reads all four result sets under the same graph lock. It adds
reference date metadata for the shared `_RoutineCard` partial and returns the
rowversion. Linked routine contents are fetched only when opened. MVC builds
the nested tree from the flat container rows, sorted by position.

If a save succeeds but refreshing the partial fails, the UI reports that the
change was saved and requires a reload. An interrupted connection also requires
a reload before retrying, avoiding accidental repeat inserts.

## Verification

Build the MVC and API projects with `dotnet build`. Build the SQL project with
Visual Studio/MSBuild and the SQL Server Data Tools workload.

Run `PlannerDb/Tests/SmokeTest.sql` only against a disposable test database. For
the editor's HTTP integration checks, point the running API at that disposable
database and run with PowerShell 7:

```powershell
./Tests/EditorSmokeTest.ps1 -ApiUrl http://localhost:5288 -MvcUrl http://localhost:5038
```

The script creates uniquely named test routines and retains them for inspection.
It tests concurrent and stale edits, ordered insertions, failed-insert rollback,
deep copies, ownership validation, cycles, invalid inputs, deletion, gym items,
search, and MVC antiforgery rejection. It must not target a wanted-data database.

Browser verification covered creation, edit-mode indicators, inline Enter saves,
nested containers, routine selection, one-use paste, reorder arrows, gym editing,
filtered-search return navigation, and nested menus at a 390px viewport.

## Schedule and settings

The navigation now includes **Schedule** and **Settings**, with links from Home.
Use Set days to enter inclusive holiday ranges or choose your normal working
week. Set days manually switches the calendar into selection mode; selections
stay in this browser tab as you move between months. Save changes applies the
entire selection atomically. Cancel selection discards the draft.

Manage routines adds or edits a recurring rule. Choose workdays, holidays,
weekdays, or combine a category and weekdays:

- **Only on** means both must match: workdays AND Monday, for example.
- **In addition to** means either may match: all workdays OR every Saturday.
- Weekdays on their own apply regardless of whether you work that day.

Open a day to add a one-off routine, remove an occurrence, restore a hidden
automatic occurrence, or change that date's holiday/work status. These changes
take priority over the recurring rule. A routine appears at most once per day.
Removing a routine in Manage routines removes its rule and all its date choices;
the original routine and its content remain in the library. Routine cards link
to their details and Back returns to the referring day.

Settings starts with **England and Wales**, bank holidays as days off, and no
assumed weekly work pattern. The other UK calendars are also available. Holidays
always take priority over workdays. Turning off bank holidays preserves your
manual holidays; removing a manual holiday restores the weekly work pattern.
Explicit workday choices cannot override an effective holiday.

Date changes are limited to today through the last day of the month 24 months
ahead, using Europe/London dates in the business layer and GMT Standard Time in
SQL Server. Earlier months can be viewed from 1900 onwards. Recurring rules are
evaluated when a month is opened: this is a planning calendar, not a historical
record of what was completed. Changing a rule or working week also changes how
previous months are displayed. No routine start/end dates are implemented yet.

### Storage and request flow

There is no pre-populated Dates table and no duplicated weekday column:

| Table | Stored information |
| --- | --- |
| `Planning.PlannerSettings` | One user's bank-holiday settings, weekly work mask and shared rowversion |
| `Planning.CalendarDayOverrides` | Manual holidays and nullable date-specific work overrides |
| `Planning.BankHolidays` | Official dates and titles, keyed by region and date |
| `Planning.BankHolidaySync` | Last successful download time |
| `Planning.RoutineSchedules` | At most one recurrence rule per routine |
| `Planning.RoutineDateOverrides` | Explicit included or excluded dates per routine |

Weekday bits run Monday=1 through Sunday=64 (all days=127). A null work override
uses the weekly pattern; false makes that date a non-workday. A manual holiday
clears an explicit work choice. A null routine-date edit removes the exception,
restoring the rule; true includes the routine and false hides it. Neutral day
rows and unnecessary exclusions for manual-only routines are removed.

`ScheduleController` in MVC validates antiforgery tokens and calls
`ScheduleApiClient`. The API routes to `ScheduleService`, which validates dates
and ranges and uses `ScheduleRules` to expand a six-week calendar snapshot.
`ScheduleRepository` calls `GetScheduleData`, `ApplyScheduleEdit` and
`ReplaceBankHolidays`; it does not issue direct table queries. The SQL procedures
use the existing graph lock to coordinate schedule edits with routine deletion.
All user edits carry the shared settings rowversion. Conflicts return HTTP 409;
the browser retains the draft and requires reloading or cancelling an outdated
selection. Successfully saved edits are not automatically retried.

Bank holidays come from the official [GOV.UK JSON feed](https://www.gov.uk/bank-holidays.json).
The API checks for updates when the calendar/settings is opened, at most once
per day, with a short cooldown after failures. Settings also offers a manual
refresh. Validated feeds replace the current cache while retaining older
historical dates and all manual holidays. An unchanged refresh does not invalidate
open selections. If a download fails, the last good cache remains and a warning
is shown. GOV.UK only supplies published dates: future years beyond the cache
are flagged. Set `Schedule:BankHolidaySyncEnabled=false` in the API configuration
when deterministic tests should not contact GOV.UK.

### Upgrade an existing database

For an existing database, follow the workout migration instructions above before
publishing the updated SQL project. To add just the schedule tables and settings,
run this additive, repeatable upgrade from the `Planner` directory:

```powershell
./PlannerDb/Scripts/UpgradeSchedule.ps1 -Server '(localdb)\MSSQLLocalDB' -Database PlannerDb
```

The script creates the new objects if absent, updates schedule procedures and
routine deletion, seeds settings only if absent, and adds the required TVP
permissions to `PlannerApplication`. It preserves existing routines and settings.
It expects the previous routine editor schema; use SQL project Publish for a new
database. Restart/rebuild the API and MVC projects after updating the database.
Settings and calendars are now owned per account. The initial singleton-profile
description predates Identity; follow `ACCOUNT-SETUP.md` for account ownership
and data-preserving setup.

### Schedule verification

```powershell
dotnet run --project ./Tests/ScheduleRules/ScheduleRules.csproj
./Tests/ScheduleSmokeTest.ps1 -ApiUrl http://localhost:5288 -MvcUrl http://localhost:5038
```

The first command runs independent calendar scenarios, holiday precedence,
date boundary/UK midnight cases, range validation and exception handling without
a database or additional test packages. The HTTP tests must target a disposable
database: they alter its global schedule settings and retain test routines.
They check transactional conflict rejection, stale versions, recurrence modes,
one-off dates, exclusions/restoration, schedule removal preserving routines,
input validation, horizon limits, MVC pages and antiforgery protection.
`PlannerDb/Tests/ScheduleSmokeTest.sql` checks bank-holiday cache versioning,
settings preservation and deletion cascades inside a rolled-back transaction.

## Workouts

The **Workouts** navigation menu opens on click, and supports touch and keyboard
navigation. **Log** starts a session from a gym routine, a previous workout, or
an empty log. Recent sessions can be reopened from that page.

- A template copies exercises, set counts and weights; completed reps start
  blank. Routine templates with more than five sets are capped at five with a
  notice. The original routine or workout is unchanged.
- Reps, weights, set counts and start/finish times are editable in log mode and
  save automatically. The pencil reveals exercise selection, per-set weights,
  insertion, movement and removal controls. Double-click the title (or press F2)
  to rename; Enter saves and Escape cancels. The disk returns to log mode.
- Exercise selectors share a catalogue with gym routines. **Create new
  exercise** adds a reusable identity; names are trimmed and matched without
  case sensitivity. Changing an entry selects a different exercise rather than
  renaming an identity already used by other routines or historical workouts.
- Each exercise has one to five sets, integer reps from 0 to 100, and decimal kg
  with up to two decimal places. A single weight applies to all sets unless
  **Per-set weights (allow dropsets)** is enabled. Switching back asks before
  replacing different weights with the first set's weight.
- Blank reps save as zero. Autosave keeps unfinished exercises and sets as a
  draft. **Finish workout** removes exercises with no completed reps and trims
  trailing zero-rep sets. Interior zero sets are retained. The same cleanup is
  applied when an expired draft is next opened or copied; history already
  excludes unused entries. This prevents autosave deleting a planned exercise
  while the user is still logging earlier exercises.
- A workout's date and timezone come from the browser's timezone at creation;
  its creation timestamp and 24-hour editing deadline come from the server.
  There is no date field to edit. Start/finish are local clock times. An earlier
  finish means the following day. Durations use UTC instants, including clock
  changes; nonexistent spring-change times are rejected and ambiguous autumn
  times use the standard-time occurrence. A missing finish remains unrecorded.
- Finishing does not lock the workout early. Corrections remain possible for
  exactly 24 hours from creation. Both the API and SQL procedure enforce the
  deadline; changing a linked routine or title cannot bypass it.
- Linking a gym routine changes only the association used by history. Deleting
  that routine later clears its ID and name association on existing workouts,
  including locked workouts. Recorded exercise history remains available through exercise filters; it no longer appears under the deleted routine.

**View Previous** compares one exercise, several exercises, or all exercises in
workouts linked to a routine. Rows run oldest to newest, ten workouts per page,
opening on the latest page. Each workout has a reps row above its kg row. Blank
grey cells mean an exercise was not performed. Shared weights span an exercise;
per-set weights occupy separate cells. Repeated entries of the same exercise
remain separate row pairs. Weights are always shown; unchanged-weight
suppression is intentionally omitted for clarity. Wide tables scroll within
their panel on smaller screens.

### Workout storage and saving

| Table | Purpose |
| --- | --- |
| `Planning.Exercises` | Per-account exercise catalogue, reused by that account's gym routines and workout logs |
| `Planning.Workouts` | Creation time, timezone/date, workout times, historical routine association, draft state and rowversion |
| `Planning.WorkoutItems` | Ordered exercise entries, stable client IDs, set counts and per-set weight flag |
| `Planning.WorkoutSets` | Reps and kg for each numbered set |

The MVC `WorkoutsController` calls `WorkoutApiClient`; the API routes to
`WorkoutService` and `WorkoutRepository`. Planning database access uses stored
procedures; Identity account access uses EF Core. Autosave sends an atomic workout snapshot after a short typing
pause. Requests are serialized within a tab, and rowversion rejects competing
edits with HTTP 409. Successful saves do not redraw the input being edited.
New edits made while a save is in flight are sent with the acknowledged version.

Creation uses an idempotency token retained in session storage until confirmed.
An unconfirmed save keeps a per-tab recovery copy. After reloading, a draft with
the same database version can resume automatically; an older draft must be
reviewed before explicitly applying it. A locked workout's recovery copy is
available for inspection only. The app does not silently overwrite another
tab's edits or automatically retry an uncertain write with a new version.

### Workout verification

```powershell
dotnet run --project ./Tests/WorkoutRules/WorkoutRules.csproj
./Tests/WorkoutSmokeTest.ps1 -ApiUrl http://localhost:5288 -MvcUrl http://localhost:5038
```

Rule checks cover blank values, numeric/set limits, duplicate entry IDs,
repeated exercises, overnight times and daylight-saving boundaries. HTTP checks
cover templates, idempotent creation, drafts, cleanup, routine independence,
concurrent saves, history pagination/filtering and antiforgery protection.
`PlannerDb/Tests/WorkoutSmokeTest.sql` additionally checks deadline enforcement,
expired draft cleanup, detached historical links and application-role
permissions. These integration scripts must use a disposable database; the SQL
test requires its name to end in `Tests`. They retain fixtures for inspection.
