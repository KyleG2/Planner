# Final active batch: implementation and acceptance gates

19 November 2026. Checked source changes and live database acceptance are separate.

| Items | Implemented source |
| --- | --- |
| K001 | API-owned Identity credential verification, enabled-account checks, lockout, cookie issuance/logout. MVC forwards credentials/cookies and keeps local return navigation. |
| A012 | JSON expiry is 401 JSON. Reauthentication opens separately with the original local return URL. The editor and known saved acknowledgement survive. No automatic replay. |
| K048 | Explicit inline time drafts within owned routine/list cards, with Save/Enter, Cancel/Escape, version checks and conflict/new-start prompts. Permanent lists have order only; referenced descendants stay read-only; duplicate timing entry points are removed. |
| A005 | Compact overdue section for unfinished past one-off tasks/lists, retaining original dates without carrying them forward. |
| A014 | Shared routine/to-do/event/task colour roles across calendar/day/cards, consistent primary/secondary/destructive treatments and independent labels. |
| K024 | Searchable existing-appointment picker, explicit Move/Copy, prefilled editable start/end times, stable retry tokens and transactional occurrence-only moves. Copies do not inherit attendance; all-day and overnight semantics remain. |
| K058 | Independent optional times on dated permanent-list links. Each compact link opens the same ongoing checklist; removing links preserves the list/checkmarks. |
| K029/K066 | Full root/origin/placement identity resumes the right planned workout, rather than matching routine/date. Current-day-only creation and normal edit deadlines remain. |
| K064/A011 | Retained daily/month context and a capture worker, independent of a browser. Uncaptured legacy dates and server-offline gaps are explicitly unavailable. |
| K065 | Explicit keep-history or Remove everywhere scope in one SQL transaction. Independent workout logs survive with routine associations cleared; older default deletion paths also retain known operational records. |

Snapshots retain captured titles, order, timing, origin/placement/source identity, calendar classification and exception context. Current/future dates continue to use current projections. A separate outcome ledger survives routine pruning and source retirement. Late recorded outcomes can correct completion metadata without changing captured structure; actual late completion dates are displayed. Retired-source archives preserve known operational data without advertising it as reconstructed historical day content.

The coordinator supports the existing single API process. A multi-instance deployment would need distributed coordination. The API cannot capture days while it is stopped; those gaps remain unavailable. Failed after-write captures are logged/marked pending without turning a known successful write into a claimed failure.

## Remaining database acceptance gate

LocalDB resolution and its known named-pipe endpoint were inaccessible from this session. No live database was upgraded or modified, and no orphan count is claimed. SQL-dependent tickets remain open.

Before using this source against normal data:

1. Back up the database and rehearse on an isolated restored test copy.
2. Apply PlannerDb/Scripts/UpgradePlanHistory.ps1 to that copy. It includes the repeat-pattern upgrade, then adds owner-scoped records/procedures transactionally.
3. Verify repeat-rule reopen, appointment transfer cancellation/retry/recurrence exceptions, per-date links/checkmarks, distinct workout resumption, retained-history removal, Remove everywhere, legacy outcome preservation, rollback, repeatability and two-account isolation.
4. Apply the verified upgrade to the intended database during maintenance, rebuild/restart both hosts and refresh. The API returns a clear update-required response before feature mutations when its public schema contract is missing.

From the Planner directory:

    .\PlannerDb\Scripts\UpgradePlanHistory.ps1 -Server '(localdb)\MSSQLLocalDB' -Database 'PlannerDb'

The installer is additive and repeatable; it does not delete existing planning rows. New tables use the existing owner filter/insert/update predicates. Source deletion never cascades into daily snapshots. No owner/account FK migration was introduced; [K003 policy/audit](Ownership-policy-2026-11-19.md) remains separate.

Legacy routine/date workout provenance cannot reliably identify a distinct placement. Existing logs remain in training history; ambiguous associations are not fabricated. Past appointments can be copied; moving them is currently blocked to protect recorded history. Verify that boundary as part of K024 acceptance.

## Reusable login contract

A second cookie client obtains GET /api/account/antiforgery, retains its antiforgery cookie and request token, then posts username/password JSON to /api/account/login with RequestVerificationToken. It retains the account cookie and obtains a fresh authenticated antiforgery token for protected writes. Logout is authenticated POST /api/account/logout with antiforgery. Client UI, safe return navigation and cookie transport remain client responsibilities. No public registration, JWT contract or permissive CORS was added.

Both hosts still validate cookie identity/security stamps. Submitted password verification now occurs in the API. Lockout remains five failed attempts for 15 minutes, with IP rate limiting at login boundaries.

## Verification

API/MVC and SQL project builds pass. SQL model validation resolves new table/procedure/security dependencies. Final regression completed 20 November 2026. Checks passed: 65 plan-feature/account-boundary checks, 57 entry checks, 66 schedule/habit checks, 37 workout checks, 11 database-free timing/source-link checks, seven Node recovery/account tests and eight previous-batch browser groups (plus eight new screenshot-task groups; see Worklog-2026-11-20.md) using actual MVC-rendered pages with controlled responses.

The account checks use real Identity password verification, cookie issuance, lockout, stamp invalidation and antiforgery with an in-memory account store. They also cover account-cookie relay and local returns. Browser checks cover inline drafts/order/conflicts, permanent links, transfer controls, removal scopes, overdue/history labels, phone layout, shared colours and expiry recovery.

These checks do not replace live SQL persistence, upgrade-repeatability, rollback or two-account database acceptance. Those remain outstanding.
