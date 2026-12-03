# Notebook changes — 11 October 2026

> Dated implementation record. Later changes and current save/navigation behaviour are recorded in [the 19 November reference](Current-behaviour-2026-11-19.md); earlier descriptions here are retained as history.

This describes the first notebook pass. The later [Day Plan release](Day-plan-2026-10-11.md) supersedes its search-filter, ordering and saving differences and supplies the cumulative migration to use for the combined update.

## What changed

- Removed the listed slogans, eyebrows and introductory paragraphs, plus comparable promotional copy on related pages. Kept field labels, validation, save status, lock information, recurrence explanations and deletion warnings.
- Simplified Home into five sections with action buttons. Removed the duplicate routine-library section.
- Centred Today on the month calendar. Schedule day pages now have previous/next day controls and a date picker in place of month controls. Removed their duplicated title, working-week information and legend. Calendar-only controls stay on the month page.
- Made habit grids narrower, with headers attached to columns and minimum widths by habit type. Wider grids scroll horizontally. Preserved space for edit controls so switching modes does not move the grid. Month/day navigation shares one location and crosses month boundaries. Removed the template legend and the day-view “Blank” key.
- Moved template deletion into a permanent three-dot menu, retaining confirmation.
- Changed workout history navigation to Search. History uses a workout-type dropdown; logging retains tabs. Fixed switching away from a particular workout so its ID is not carried into the other type. Both dropdown choices remember the type for subsequent navigation.
- Matched pagination styling across workouts, templates, to-dos and routine-selection dialogs. Single-page results have no pager or “Page 1 of 1” message.
- Shortened search-card and picker titles to 30 characters plus an ellipsis. Full names remain in the data, detail pages and title attributes.
- Changed to-do creation navigation: a form returns to the type chooser; the chooser returns to Search to-dos.
- Removed obsolete styles belonging to the deleted layout elements.

Phone-sized browser preview (390 × 844):

![Compact habit month grid](habit-grid-phone.png)

## Workout rest

Rest is entered as minutes and seconds and stored as total seconds. Routine settings are copied into new workouts; copying a previous workout also copies its rest settings. Each workout keeps its own snapshot, so changing it does not edit the routine.

Entering positive reps and pressing Enter or leaving the field starts one timer. Entering reps for another set restarts it with that exercise and set shown. Changing weights or rest settings alone does not start it. A zero duration disables timing for that exercise. The timer uses an absolute deadline, so a sleeping phone does not extend rest. It survives a reload in the same tab. At zero it flashes for one minute, then disappears; users can dismiss it earlier. Reduced-motion preferences disable flashing.

Existing logged workouts did not store rest. Their new value defaults to zero; it can be entered on editable workouts. Existing routine rest values and logged reps/weights are preserved.

## Design differences for Kyle to review

These remain as choices for a later pass:

| Area | Current difference | Possible change |
| --- | --- | --- |
| Search filters | Routine and to-do filters collapse; template and workout filters remain visible. | Give every search page the same collapsible panel. |
| Cardio editing | Cardio fields remain editable until locked; strength logging has a pencil for layout changes while reps and weights remain editable. | Add a cardio edit mode for title/activity/notes if useful. |
| Workout ordering | All strength workouts list newest first. Strength exercise progress and cardio progress run oldest first and open at the latest page. | Keep the distinction between finding logs and comparing progress, or make ordering uniform. |
| Saving | Routine edits save individually, workouts and habits save automatically, and to-do definitions use Save. | Standardise further if the different behaviours feel surprising. |

## Verification

Completed locally against disposable `PlannerAccountsTests`, with synthetic accounts and records:

- Website, API and SQL project builds.
- 29 workout rule checks and JavaScript syntax checks.
- Timer boundary tests, including the one-minute zero phase and delayed callbacks.
- SQL checks for routine rest copying, saving, copying from a previous workout and preservation of sets. Applied the migration twice to verify reruns; SQL test records rolled back.
- Signed-in HTTP checks for rest copying and autosave through MVC → API → database, workout-type switching and preference persistence, and responses from changed pages.
- Browser checks at 390 × 844: habit headers and grid alignment, stable edit/view and month/day positions, cross-month navigation, template deletion confirmation/cancellation, title truncation, single-page pager removal, to-do back navigation, schedule day navigation and centred Today.
- Browser checks for starting rest on Enter and blur, expiry, reload restoration and weight-only edits.

The package vulnerability lookup was unavailable during one test-project build. Compilation and tests succeeded. Physical Android testing, a full regression pass through every modal and production deployment remain separate checks.

## Update the local development database

This release changes the database. Stop the local website and API, back up the development database, then run from the Planner folder:

```powershell
.\PlannerDb\Scripts\UpgradeWorkoutRest.ps1
```

The defaults are `(localdb)\MSSQLLocalDB` and `PlannerDb`. If yours differ:

```powershell
.\PlannerDb\Scripts\UpgradeWorkoutRest.ps1 -Server '(localdb)\YOUR_INSTANCE' -Database 'YOUR_DATABASE'
```

Restart the API and website afterward. This requires the earlier account/ownership upgrade. Do not rerun initial account setup. The account-upgrade script also includes rest for older installations.

## Update the deployed server

Follow `deploy/UPDATE-GUIDE.md` for building, uploading and verifying a release. Releases now include reviewed migrations under `ops/Migrations`.

For this release, use the database-change command. Replace `planner-NEW` with the actual uploaded and extracted release folder:

```bash
sudo python3 ~/planner-NEW/ops/planner_server.py deploy ~/planner-NEW \
  --migration ~/planner-NEW/ops/Migrations/20261011-WorkoutRest.sql
```

The helper stops the apps, takes the pre-update backup, applies the migration in a transaction, installs the release and checks health. Do not run the SQL separately on the server and then deploy without the migration option: the helper must record the schema change itself. Do not restore the development database over the live database.

After successful deployment:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py check
```

On your phone, refresh the app, start a workout from a routine with rest configured, enter reps and check the countdown. Check existing records, habits, schedule navigation and search pages. If deployment fails after migration, follow the migration-recovery section of the update guide; do not delete its pending-migration marker or repeatedly apply the SQL.

No changes from this task have been applied to your normal development database or live server.
