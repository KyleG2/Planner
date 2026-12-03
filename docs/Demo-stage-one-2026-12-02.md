# Portfolio demo: first implementation, 2 December 2026

> Historical stage-one snapshot. The [current demo review guide](Demo-samples-and-lifecycle-2026-12-02.md)
> supersedes the sample content, restart flow, local setup and test counts below. The expanded
> samples and visitor interface are now implemented; persisted SQL/device acceptance remains
> pending. Kyle chose kylesplanner.co.uk and plans to retain the existing OVH VPS; see the
> [current hosting plan](Public-demo-hosting.md). The shortlist below records earlier research.

Status: local implementation for review. Public release, hosting purchases, domain registration,
the full sample dataset and onboarding tutorial remain pending Kyle's review. Maximum ongoing
budget: **£20/month including hosting and the domain's annual cost spread over twelve months**.

## Application review

| Area | Finding | Consequence for the demo |
| --- | --- | --- |
| Runtime | .NET 10 MVC website, separate API, SQL Server project targeting SQL 170, stored procedures and an optional EF planning slice | Hosting must support both .NET hosts and the SQL features; a static website host is insufficient. |
| Accounts | Shared ASP.NET Core Identity cookie; passwords/lockout and enabled-account/security-stamp checks; no public registration | Temporary visitors use separately validated, password-free principals, without creating reusable accounts. |
| Ownership | API derives owner GUID from the protected principal; SQL connections stamp session context; RLS filters and blocks owned rows | Each visitor receives a new owner GUID. Public inputs never select a planner owner. |
| Browser clients | MVC forwards only the current request's cookie and antiforgery credentials; pooled clients have no shared cookie jar | Demo issuance uses the same reviewed cookie relay. |
| Expiry | Ordinary accounts have an eight-hour sliding cookie | Demo tickets have no sliding refresh and a two-hour absolute ceiling; persisted activity controls the shorter idle period. |
| Deployment | Existing scripts target a private Ubuntu/Tailscale deployment, separate restricted SQL logins and protected shared keys | The public demo needs a separate database, key configuration, public HTTPS hostname and deployment rehearsal. Existing private routing is unchanged. |
| Deployment checks | The API runtime check still rejected direct SELECT despite the existing limited EF grants | Updated to require that no private rows are visible without an owner; the website retains its blanket planning-table denial. |
| Dependencies | Existing builds reported NU1902/NU1903 for transitive System.Security.Cryptography.Pkcs versions 9.0.4/9.0.13 | Resolve and re-test before public release. No dependency upgrade is bundled into this first demo implementation. |
| Repository | Many existing uncommitted files, generated release/backup material in local folders, and a long implementation-history README | Preserve this work. Before making the repository public, review the exact tracked file list/history and secrets, then simplify the README around setup, architecture, validation and the live demo. No history rewrite or push was performed here. |

## Implemented behaviour

- `/Demo` offers an antiforgery-protected **Try the demo** form. Signing in needs no password,
  email address or registration. In an enabled demo deployment, an unauthenticated page request
  leads to this entry point.
- A random start intent provisions one visitor session and its synthetic planner in one SQL
  transaction. Concurrent retries with that intent return the same planner. Failed seeding rolls
  back both content and metadata before a cookie can be issued.
- Enabled demo deployments redirect the normal login page to the demo entry and disable the
  password-login API. If a separate Identity connection is configured, it must target the same
  dedicated demo database, preventing accidental use of the personal account store.
- The ticket contains one session GUID and one planner-owner GUID. Both must match an active
  record on every authenticated request through **both** hosts. Demo and normal tickets use
  separate data-protection application names.
- Navigation/refresh and tabs in one browser share the same temporary planner. Separate browsers
  receive different owners. Normal owner-change handling clears recovery drafts at end/restart.
- Default inactivity: **30 minutes**. Absolute lifetime: **120 minutes**. Document navigation and
  trusted pointer/keyboard input count as activity. Status polling, visibility changes and feature
  background refreshes do not. A live session is required before an activity update is accepted.
- An **End demo** action revokes access immediately. **Restart demo…** opens a confirmation page;
  confirming ends the old session and returns to the entry page, where a fresh demo can be started.
- The API cleanup worker runs at startup and once per minute, in batches of at most ten owners.
  Ended/expired planners are deleted transactionally, with the graph mutation lock and an explicit
  owner condition on every deletion. Failures are retried. Hosts that are asleep/offline clean up
  on their next run; expiry still blocks access while cleanup is delayed.
- SQL RLS also checks the demo state/deadlines. This blocks an already-authorized but delayed
  request from writing data after expiry or cleanup. Small anonymous tombstones remain in the
  internal registry: random IDs, start intent, dates, timeout, seed version and state. Planner
  content is removed; there is no email, password or IP in this registry. Tombstone compaction is
  a later operational task, and must preserve protection against delayed writes.
- Provisioning has per-IP request limits and a global capacity cap (20 unpurged sessions by
  default). Failed cleanup therefore stops new provisioning rather than allowing unbounded
  planner-data growth. These process-level rate limits need a shared edge limit if scaled to
  multiple website instances.

The provisional `starter-v1` dataset contains a morning routine, a task for today, a permanent
ideas list, a gym routine, a finished example workout and the current month's numeric habit.
It uses synthetic content and dates relative to session start in Europe/London. It contains no
copy of Kyle's planner. Fuller sample content and the tutorial are deliberately later work.

## Local review setup

The feature defaults to **off**. The normal planner configuration and operational database have
not been changed. Both application and SQL provisioning require a database name ending in
`_Demo` or `_DemoTest`. Create the demo from the current schema, never from a backup containing
private planner data.

From the `Planner` directory, in a normal PowerShell session on the PC:

```powershell
.\deploy\Prepare-DemoReview.ps1
```

This builds the SQL project, creates a **new** `Planner_Demo` LocalDB database, publishes the
schema and initializes empty Identity tables for the existing account infrastructure. It refuses
to overwrite an existing database and never creates a public endpoint. It requires local SQL
access, Visual Studio SSDT/MSBuild and SqlPackage; tool paths can be supplied as parameters.
If preparation fails part-way, keep the new database for inspection before retrying.

In **each of two new PowerShell windows**, from `Planner`, apply these process-local settings:

```powershell
$env:ASPNETCORE_ENVIRONMENT = 'Development'
Remove-Item Env:PLANNER_CONFIG_FILE -ErrorAction SilentlyContinue
$env:ConnectionStrings__PlannerDb = 'Server=(localdb)\MSSQLLocalDB;Database=Planner_Demo;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
$env:ConnectionStrings__PlannerIdentity = $env:ConnectionStrings__PlannerDb
$env:PlannerDemo__Enabled = 'true'
$env:PlannerHosting__BehindTailscale = 'false'
$env:PlannerIdentity__KeyRingPath = Join-Path $env:LOCALAPPDATA 'Planner\DemoReviewKeys'
$env:PlannerApi__BaseUrl = 'http://localhost:5188'
```

In the first window:

```powershell
dotnet run --no-launch-profile --project .\Planner.Api\Planner.Api.csproj --urls http://localhost:5188
```

In the second window:

```powershell
dotnet run --no-launch-profile --project '.\Planner App\Planner App.csproj' --urls http://localhost:5187
```

Open `http://localhost:5187/Demo`. Use a separate browser or private window for the second visitor.
These settings last only for their PowerShell windows. Keep the normal app closed during local
review because cookies are scoped to hostnames, rather than port numbers. The data-protection
discriminator prevents normal-account tickets from authenticating as demo tickets.

Optional settings (same values on both hosts): `PlannerDemo__IdleMinutes`,
`PlannerDemo__LifetimeMinutes`, `PlannerDemo__MaximumSessions`, `PlannerDemo__TimeZoneId`,
and `PlannerDemo__SourceUrl` (an HTTPS github.com repository URL). Public deployment must use
production settings, verified SQL/API TLS, private shared keys and explicit AllowedHosts.
The website SQL login additionally needs only `EXECUTE` on `PlanningInternal.DemoSession` for
demo validation; the deployment provisioning utility now grants that narrow permission.

## Verification and outstanding acceptance

`Tests/DemoSessions` exercises the real MVC/API controllers, antiforgery and encrypted-cookie
relay against an injected, clock-controlled session store. It verifies distinct visitor identities,
same-browser tabs, retry identity, idle/absolute expiry, activity, end/reset and old-cookie replay.
`Tests/DemoActivity.test.cjs` verifies that only trusted input sends activity and polling stays read-only.

Results from this environment:

| Check | Result |
| --- | --- |
| Real MVC/API demo HTTP, cookie and antiforgery harness | 53 checks passed |
| Existing plan-feature and account boundary harness, including demo login guards | 67 checks passed |
| Production key/proxy/configuration harness, including demo/normal protection separation | 20 checks passed; Unix permissions still require Linux rehearsal |
| Existing Chrome UI regression suite | 162 checks passed |
| Browser draft ownership, demo activity, cardio recovery and workout-rest Node tests | Passed |
| Solution and deployment-tool builds | Passed; existing package advisories remain |
| Demo SQL acceptance executable | Builds; database execution remains pending |

From `Planner`, the demo-specific checks can be rerun with:

```powershell
dotnet run --project .\Tests\DemoSessions\DemoSessions.csproj
node --test .\Tests\DemoActivity.test.cjs .\Tests\BrowserAccountMarker.test.cjs
```

The SQL project build validates the schema/procedure model. **Persisted SQL acceptance remains
required:** this Work Mode process cannot access the PC's LocalDB registry or SQL shared-memory
endpoint. No operational database was modified to work around that restriction.

To run the SQL checks, first prepare a fresh test-only database:

```powershell
.\deploy\Prepare-DemoReview.ps1 -Database Planner_DemoTest
$env:PLANNER_DEMO_TEST_CONNECTION = 'Server=(localdb)\MSSQLLocalDB;Database=Planner_DemoTest;Integrated Security=True;Encrypt=True;TrustServerCertificate=True'
dotnet run --project .\Tests\DemoSessionsSql\DemoSessionsSql.csproj
```

That harness checks actual competing starts, RLS isolation, cleanup coverage of every owned table,
survival of another visitor and a normal-owner sentinel, blocked late writes, idle expiry,
rejected resurrection and restricted-runtime-role provisioning. Synthetic fixtures remain in
the test database for inspection. It refuses other database names.

Before publication: run those SQL checks, review the full interactive experience, finalize sample
content, fix the existing vulnerable dependencies, rehearse the chosen hosting/key/permission
setup, confirm domain availability and the checkout total, then seek Kyle's release approval.

## Hosting and domain shortlist

Prices checked on 2 December 2026; original provider currencies are retained. Checkout tax,
exchange/card fees, capacity, billing term and renewal totals still need confirmation.

| Option | Published price | Fit and remaining checks |
| --- | --- | --- |
| SmarterASP.NET Premium | US$7.95/month advertised, same listed renewal; quarterly or annual prepayment. Multiple application pools, 3 GB pool allocation and 10 GB SQL space | Inexpensive candidate for two .NET hosts. Provider lists .NET 10, SQL Server 2025 and free Let's Encrypt SSL. Rehearse separate pools, shared protected keys, verified SQL TLS, restricted users/RLS and cleanup after an idle recycle. The standard free trial advertises one site, so confirm a suitable two-host rehearsal with the provider before relying on it. Allow approximately £10–12/month including domain/tax/FX headroom; this is a planning allowance, not a checkout quote. |
| Hetzner CX33 x64 VPS | €8.49/month excluding VAT and IPv4 in the published June price adjustment; IPv4 €0.50/month extra; optional backups 20% of server cost | Close fit for existing Ubuntu deployment work and more runtime control. Requires administration and a public reverse proxy/HTTPS configuration. Cost-optimized stock is currently advertised as unavailable, so it is conditional on stock and a fresh checkout quote. Keep the full total below £20/month. |

Provider sources: [SmarterASP plans](https://www.smarterasp.net/hosting_plans),
[billing and trial FAQ](https://www.smarterasp.net/faq),
[SQL Server hosting](https://www.smarterasp.net/sql_2025_hosting),
[Hetzner price adjustment](https://docs.hetzner.com/general/infrastructure-and-availability/price-adjustment/),
[CX stock/specification page](https://www.hetzner.com/cloud/cost-optimized/),
[IPv4 pricing](https://docs.hetzner.com/cloud/servers/primary-ips/overview/),
[backup billing](https://docs.hetzner.com/cloud/billing/faq/).

| Candidate name | Porkbun first year, non-premium | Published annual renewal |
| --- | --- | --- |
| `kylesplanner.co.uk` | US$4.37 | US$5.66 |
| `kylesplanner.uk` | US$4.37 | US$5.66 |
| `kylesplanner.net` | US$12.52 | US$12.52 |
| `kylesplanner.com` | US$11.81 | US$11.81 |

These are extension prices from the [registrar's price list](https://porkbun.com/products/domains),
**not confirmation that these exact names are available or non-premium**. The interactive
availability lookup could not be completed here. My first choice for value is `kylesplanner.co.uk`;
`kylesplanner.net` is a reasonable alternative if Kyle prefers it. Check the exact name and renewal
in checkout before purchase. A single domain is sufficient; buying every extension is unnecessary.

Tailscale Funnel only supports hostnames in the tailnet's `ts.net` domain. A purchased name cannot
simply be CNAMEd to Funnel for branded HTTPS. Use the chosen host's custom-domain HTTPS, or a
properly configured public reverse proxy; a redirect would change the visible address to `ts.net`.
Source: [Tailscale Funnel limitations](https://tailscale.com/docs/features/tailscale-funnel).
