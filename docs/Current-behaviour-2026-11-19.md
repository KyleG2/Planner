# Current behaviour and open proposals

Reviewed against source on 19 November 2026 for A015, K025 and K010. This is the current navigation/saving reference; older dated reviews remain implementation history.

## Authentication

The browser submits login to MVC, which forwards credentials to API AccountController. The API uses Identity UserManager/SignInManager and EF Core, checks enabled accounts/lockout and issues the shared cookie. MVC relays account cookies and restricts return navigation. Both hosts still validate cookie identity/security stamps. No public registration or token login contract was added.

Sources: [MVC AccountController](../Planner%20App/Controllers/AccountController.cs), [API AccountController](../Planner.Api/Controllers/AccountController.cs), [Identity configuration](../Planner.Identity/IdentitySetup.cs), [API owner resolution](../Planner.Api/Infrastructure/AuthenticatedOwner.cs). The browser marker is for local-draft cleanup, not authorisation.

## Saving as implemented

| Scenario | Commit behaviour |
| --- | --- |
| New to-do/list and schedule recurrence/date modal | Explicit Save; dirty Cancel/Escape/backdrop requests a deliberate discard |
| Habit definitions and automatic conditions | Explicit Save/Cancel; previous-month browsing writes nothing; Use this setup copies definitions/conditions without outcomes |
| Habit daily values | Save as entered, within the existing correction window |
| Strength/cardio measurements and session measurement times | Autosave, subject to their existing edit deadlines |
| Standalone session/to-do Rename | Save or Enter; Cancel/Escape handles the local draft; blur does not commit |
| Routine inline title/step/container text | Enter commits; Escape cancels; blur does not commit |
| Planned times within owned edit-mode cards | Save time or Enter commits each staged time; Cancel/Escape restores it; ordering applies immediately after any required conflict confirmation |
| Existing to-do structure and workout structure | Existing autosave remains; closing edit mode waits for saves |
| New routine item | Explicit Save; existing exercise prescriptions retain autosave |

A later page-level Save is not required after a scheduling dialog has acknowledged its save. Unknown write outcomes require review/reload; recovery data is not automatically replayed. The full structural-editor explicit-save conversion is optional backlog work (K073), not current functionality. See [monthly setup and editing details](Monthly-setup-and-editing-2026-11-19.md).

## Habit navigation

Home and the navbar lead to one monthly tracker. Empty months offer **Use a previous month** or **Start a fresh set of habits**. The chooser previews earlier habit-bearing months; source and target are independent. Existing template data is retained under Archived templates, and old template links redirect to that preview. Daily results are never copied, populated months are not overwritten by initial setup, and copying is not automatic inheritance.

## Small navigation decisions

Appointment management for an empty or single-page day keeps Add prominent and hides its redundant name search. Multi-page day lists and active queries keep search, including zero search results. Month-wide management and the existing to-do picker remain searchable. Moving/copying an existing appointment is separate pending work (K024).

Home keeps labelled text cards and actions. K010 is resolved by omitting decorative feature icons: the existing headings/actions communicate each destination, and icons add no useful distinction. No icon-only navigation or extra mobile-card width is introduced. If meaningful icons are added later, labels must remain visible and decorative SVGs must use aria-hidden=true.

## Implemented source versus pending work

| Area | Current status |
| --- | --- |
| Shared repeat-pattern controls | Implemented in source; K083 still awaits the documented database upgrade and real persistence verification |
| Printing | K067-K069 source implemented 24 November: saved same-tab preview, A4 Day Plan, rectangular 90 × 130 mm cards and optional mirrored duplex pairing. Physical print acceptance remains open; see Printing-implementation-2026-11-24.md. K071/K072 remain proposed. |
| API-owned login | Implemented; checked with real Identity components and a controlled account store |
| Historical snapshots and retirement scopes | Implemented source; K064/A011/K065 await upgrade and live SQL acceptance |
| Permanent-list links, appointment move/copy, planned-session identity | Implemented source; K058/K024/K066 await upgrade and persistence verification |

The [printing implementation](Printing-implementation-2026-11-24.md) supersedes the earlier square-card proposal and documents the remaining physical print checks. [Repeat-pattern upgrade instructions](Repeat-pattern-upgrade-2026-11-19.md) explain the pending upgrade. These documentation changes do not close the related implementation tickets.


See [the final active-batch implementation and verification gates](Final-active-batch-2026-11-19.md) before deploying this source.
