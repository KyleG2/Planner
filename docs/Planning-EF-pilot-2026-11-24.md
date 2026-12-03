# Planning EF Core pilot

K002 is staged. This implementation supplies a separate `PlanningDbContext`, real EF routine queries and real EF draft inserts/updates. Identity keeps its context. The SQL project remains schema authority; application startup never runs migrations or `EnsureCreated`.

`PlanningPersistence:UseEfCore` defaults to false. Setting `PlanningPersistence__UseEfCore=true` selects the pilot after database acceptance. False uses SQL implementations of the same routine/draft contracts, including the new structural editor. This is a rollout control, with no additional product choice.

## Migrated surface

| Operation | Pilot | Preserved contract |
| --- | --- | --- |
| Routine search | EF joins, literal substring filtering, SQL paging | Type filter, newest creation/ID ordering, total count, account scope |
| Routine aggregate | EF header, owned descendants, display targets | Placement IDs, order, linked identities, gym prescriptions, UTC timestamps, rowversion |
| Draft read | EF without tracking | Owner-only document and immutable receipt |
| Draft begin | EF insert in graph-locked transaction | Retry identity, one open draft per saved source, source/timing checks |
| Draft autosave/discard | EF tracked updates and rowversion | Immutable baseline/source, optimistic concurrency, no active changes |
| Draft publication | Retained SQL transaction | Atomic structure, supporting creations, order/times, progress/history, receipt |

## Invariants and retained SQL

Ownership is required before EF or ADO.NET opens a connection. The EF interceptor stamps `PlannerOwnerId` after every synchronous/asynchronous open, including pooled reuse. Query filters add account isolation; SQL RLS remains authoritative. Browser owner identifiers are never accepted.

Multi-query aggregate reads and draft writes acquire the existing per-owner graph lock. Draft saves have their own EF transaction. Publication uses a separate complete SQL transaction after draft saving is acknowledged; it does not partly share an ambient EF/ADO.NET transaction.

EF may insert drafts and update working content, discard state and modification time. Context guards reject ownership, baseline/source and receipt changes. Routine graph entities are read-only through EF. SQL permissions mirror this: nine mapped tables permit SELECT; only drafts permit INSERT and selected-column UPDATE; other planning tables retain explicit CRUD denials. `RoutineTypes` is shared; owned tables retain RLS. The old schema-wide DENY is explicitly removed because object grants cannot override it.

Graph mutation, source retirement/deletion, calendar rules, progress, workouts, habits and daily history retain their procedures. Publication preserves existing cycle/type checks, unique placements, position compaction, completion locks, progress and history rules. `PlanningInternal.CommitStructuralDraft` has no direct application-role execution grant.

This is the first migration slice. Further domains need their own invariant inventory, parity, rollback and restricted-role acceptance before cutover.

## Acceptance and rollback

Apply `PlannerDb/Scripts/UpgradeApprovedChanges.ps1` to a restored backup after the previous identity, habits and plan-history upgrades. `-OutputScript <path>` prepares a reviewable script without changing a database.

The opt-in `Tests/ApprovedChangesSql` harness requires an upgraded clone named `*_ApprovedChangesTest`. Set `PLANNER_ACCEPTANCE_CONNECTION` to its administrative connection string, then from `Planner` run:

```powershell
dotnet run --project .\Tests\ApprovedChangesSql\ApprovedChangesSql.csproj
```

It creates a temporary restricted database principal and two synthetic owners. It compares EF/procedure results, checks stable identity, draft save/discard/publish/retry, forces failure after supporting inserts to prove rollback, checks narrow grants/RLS, and alternates owners across pooled EF/ADO.NET connections. The principal is removed afterward; synthetic rows remain in the clone for inspection. Never target an operational database.

Database-free checks validate mappings, UTC conversion, account filters and write guards. Chrome checks intercept synthetic responses. Neither establishes persisted SQL parity. LocalDB was inaccessible during implementation: the persisted harness is compiled but unexecuted, and EF cutover remains disabled.

After clone acceptance, back up the operational database, apply the upgrade, restart both hosts and smoke-test SQL mode before enabling EF. Roll back EF by switching its setting false and restarting the API. Keep the additive schema and temporal-habit-aware application version: an older habit editor does not understand retained definition history. Retain a database backup for full rollback.

Implementation references: [interceptors](https://learn.microsoft.com/en-us/ef/core/logging-events-diagnostics/interceptors), [transactions](https://learn.microsoft.com/en-us/ef/core/saving/transactions), [concurrency](https://learn.microsoft.com/en-us/ef/core/saving/concurrency).
