# Monthly habit setup and editing decisions

Implemented 19 November 2026 for K051, K052, K053, K062, K075, A010 and A018.

The tracker is the only habit-tracking screen. An empty month offers **Use a previous month** and **Start a fresh set of habits**. The source chooser lists earlier months containing definitions and previews their habit names, types and automatic-condition flags. Browsing uses a read-only endpoint; **Use this setup** is the write. Copying allocates independent habit IDs, rewrites internal habit dependencies and never copies daily records. Existing populated months cannot be overwritten by initial setup. Habit definition/condition forms require Save; daily recorded values retain autosave.

Existing independent templates are retained as archived sources. Nothing is deleted or automatically migrated. The account-owned source response inventories their titles and definitions. The old data model does not store import provenance, so prior use cannot reliably be reconstructed from month copies; retaining every legacy template avoids guessing which ones are unused. Old Templates/Template links redirect to the tracker and open archived previews. Imports are allowed only into an empty editable month. Source versions and target versions are checked; a source belonging to another account is unavailable in the owner snapshot.

Add habit sits immediately above the grid in edit mode. The false tracker/library parent relationship is removed. Setup Cancel returns to the target month, and previewing never changes its month controls.

## Explicit edits and recovery

K044 and K074 expose Rename through routine, to-do and session options. Standalone edits use Save/Cancel or Enter/Escape; blur is not a commit action. Session measurement times keep logging autosave. Planned time fields have Save/Enter and Cancel/Escape; conflict previews and optimistic versions still apply. Read-only sessions explain why Rename is unavailable.

K060 guards typed to-do creation drafts on Cancel, internal Back and same-tab navigation. Habit, routine-item, nested exercise-creation, shared-entry and planned-time dialog dismissal paths share dirty rules. Routine recovery copies expose the attempted command for review and never replay it automatically. Browser unload warns while dirty or saving. Valid attempted writes retain account-scoped recovery copies when unconfirmed; recovery does not automatically resubmit a mutation. A committed scheduling dialog needs no later Save day plan.

## Sorting

K032 removes the static Most recently modified first phrase. The to-do selector supports:

| Value | Field/direction | Stable tie-break |
| --- | --- | --- |
| modified (default) | ModifiedOnUtc descending | Id descending |
| name | Title, ordinal case-insensitive ascending | Id ascending |
| nameDesc | Title, ordinal case-insensitive descending | Id ascending |

Filtering precedes sorting; sorting precedes paging. The URL and detail return URL retain the selected sort. The default order is unchanged. A future selector for other libraries should use their existing modified timestamp, title/name and immutable ID; created-date ordering would be an explicit additional choice, not a fallback that silently changes modification semantics.

## Browser account marker review — K004

The current raw account GUID marker is retained for draft cleanup. It is an identifier, not a credential. Editing data-planner-owner can influence this browser's draft partition/cleanup, but cannot select the API owner. MVC forwards the authenticated account cookie, the API resolves AuthenticatedOwner.Id from a validated NameIdentifier claim, and the connection factory sets SQL PlannerOwnerId from that owner. The row predicate compares stored OwnerId with that SQL session context; it never reads the HTML marker.

On an account change or sign-out, site.js clears planner-prefixed session/local storage while preserving unrelated application keys. Cross-tab owner changes and back/forward-cache restoration force an account recheck. Tests cover this cleanup and the claim-derived owner boundary without requiring a live database.

An opaque, stable per-account browser marker remains an optional privacy-minimisation alternative. It would remove the raw GUID from markup but would not improve authorisation; it also requires stable generation/key management. There is no functional reason to change the marker during this UI cleanup. Server ownership checks remain mandatory whichever representation is used.

API-owned login, owner foreign keys, full historical snapshots, print features and the optional structural-draft conversion remain separate backlog work; this document does not present them as shipped.


## Verification

API build and the MVC Razor fixture build passed. The focused checks passed: 66 schedule/habit service checks, 57 entry checks, four claim-derived owner checks, six Node account-cleanup/cardio-recovery tests and 18 browser groups against actual MVC-rendered pages with controlled responses. Browser checks include desktop/phone viewport layout, source eligibility/preview/copy, explicit condition saves, dirty Cancel/Escape/backdrop handling, nested-dialog context, rejected and uncertain saves, recovery without replay, sorting/paging, view-mode renaming, locked explanations and planned-time cancellation/correction.

The database schema and stored procedures are unchanged in this batch. Live SQL persistence and physical-device testing were not performed.
