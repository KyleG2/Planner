# Approved changes — 24 November 2026

Kyle approved K063, K073 and staged K002 in `Planner_Final_Three_Draft_Specs.md`, then requested exercise removal, contextual help and simplified to-do types. Source changes are in the existing checkout; unrelated local work has been retained.

## Implemented source

- **Workout logging:** visible Remove exercise in Edit mode, confirmation and versioned snapshot saving. Other exercises/measurements, the catalogue and routine stay intact. Locked workouts remain read-only. Heading CSS limits its selector overlay to the selector.
- **Contextual help:** question-mark controls for routine types, three to-do choices, recurrence, automatic conditions and per-set weights. Hover/focus reveals help, touch/click can pin it and Escape dismisses it. Modal tooltips stay in their dialog layer; removed controls release tooltips.
- **To-dos:** exactly Single to-do / To-do list / Permanent list at creation. Recurrence lives inside new single/list forms. Existing recurring singles appear in To-dos, with compatible legacy links, filters, completion and printing. Internal S/T and O/R codes preserve IDs, occurrences, outcomes, dependencies and history. See `Todo-simplification-proposal-2026-11-24.md`.
- **K063:** monthly additions, dated meanings and retirement preserve earlier definitions/results. Inactive cells say Not tracked. Recording and automatic evaluation resolve the date's definition. Kind changes retire the old identity and create another. Future additions, retirement, revisions and kind replacements can be cancelled; cancelling a kind change restores the old habit and removes its replacement together. Dependency validation covers remaining dates. There are twelve active habits per date and a separate retained-history bound. Month setup copies only definitions active at source-month end into fresh IDs. Record corrections remain today plus the previous five days.
- **K073:** new/existing routine and to-do editors use private server drafts. Autosaves never alter active definitions. Explicit Save publishes structure, supporting creations, order and times in one graph-locked transaction; Cancel discards the session. Stable IDs preserve progress, new identities remain provisional, references/copies have version checks and committed drafts retain retry receipts. The browser supports refresh/local recovery, cross-tab conflicts, a downloadable draft recovery copy, saved-version review and checking uncertain publish outcomes. Linked definitions stay separate. Calendar placement and actual checkmarks/measurements remain separate workflows. Scheduling a saved to-do keeps its name/items.
- **K002 pilot:** separate EF context, owner interceptor, real EF routine reads and draft writes, rowversion/write guards, narrow SQL permissions and a reversible repository switch. Publication and other domains retain reviewed SQL commands. See `Planning-EF-pilot-2026-11-24.md` for exact scope and later migration stages.

## Verification

Final checks passed:

| Check | Result |
| --- | --- |
| API / MVC builds | Passed, zero errors |
| SQL project / generated upgrade | DACPAC built; generated SQL parsed without errors |
| New history, draft identity and EF mapping/write guards | 43 checks passed |
| Rendered-page Chrome checks | 43 checks passed, including phone layout |
| Existing entry / schedule / workout rules | 57 / 66 / 37 checks passed |
| Existing plan/account / printing / owner boundaries | 65 / 52 / 4 checks passed |
| JavaScript regressions | Printing model, rest timer, account markers and cardio recovery passed |
| Changed JavaScript syntax / scoped whitespace | Passed |
| Persisted EF/SQL acceptance harness | Compiled; not executed because LocalDB is inaccessible |

Chrome uses actual Razor views with synthetic intercepted responses. Its checks cover three to-do choices, recurrence, hover/focus/Escape/modal help, private autosave, incomplete drafts, reload, Cancel, stale/uncertain saves and publish receipts, historical habit names/conditions and Not tracked boundaries, workout removal/reload, other measurements/catalogue preservation, locked workouts and mobile controls.

`Tests/ApprovedChangesSql` is a compiled opt-in acceptance harness for a disposable upgraded clone. Persisted SQL parity, restricted-role rollback and performance acceptance remain pending: this session cannot access LocalDB's registry/server. No operational database upgrade has been applied. `PlanningPersistence:UseEfCore` remains false by default.

## Database rollout

From `Planner`, prepare a script for review or apply it after a backup and successful clone acceptance:

```powershell
.\PlannerDb\Scripts\UpgradeApprovedChanges.ps1 -OutputScript C:\workspace\Planner-approved-upgrade.sql
# Apply to the intended target after clone acceptance:
.\PlannerDb\Scripts\UpgradeApprovedChanges.ps1 -Server '(localdb)\MSSQLLocalDB' -Database 'PlannerDb'
```

The transactional upgrade requires the preceding identity, habits and plan-history schema. It adds draft storage/RLS/publication, updates habit persistence and replaces the old schema DENY with reviewed object/column permissions. The API returns an actionable 503 while required public procedures are missing. The EF pilot remains disabled until its persisted acceptance passes.

## Behaviour to review

A source or draft changed elsewhere causes a conflict instead of overwriting newer work; the private draft and recovery input remain. This release does not automatically merge conflicting structures. Review/reapply against the latest version, or discard the draft. Existing saved to-do kinds remain fixed; create a new recurring definition when a one-off needs a different recurrence kind.

The first EF slice is implemented; broader repository migration and operational cutover remain open K002 stages. Do not mark the whole EF refactor or database acceptance complete based on builds or browser fixtures.
