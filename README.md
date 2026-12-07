# Planner

A personal planning app by Kyle Gillespie, built with ASP.NET Core MVC, a separate .NET API
and SQL Server. It brings daily plans, reusable routines, to-do lists, habit tracking and
workout logs into one place.

**Interactive demo:** prepared for local review. The planned address is **kylesplanner.co.uk**;
the public demo has not been released. It will offer **Try demo** with a private, pre-populated
temporary planner for each visitor, without registration. Changes last for that session and
are discarded after ending, restarting or expiry.

## What you can do

- Plan days and weeks with one-off or repeating tasks, appointments, routines and lists.
- Build reusable routines, including routines that link to other routines.
- Track numeric, time and success habits, with optional results derived from other activity.
- Log strength workouts and cardio, then explore training history.
- Edit routine/list structure in a private draft before publishing changes.
- Use responsive layouts and print daily plans or to-do cards.

## How it is built

The website renders Razor views and calls the API over HTTP. The API runs business rules and
owner-scoped persistence. SQL Server procedures and row-level security enforce ownership;
the staged EF Core planning slice remains configurable. ASP.NET Core Identity provides normal
account authentication. Demo sessions use separate password-free principals and a dedicated
database, with server-enforced expiry and cleanup.

| Project | Responsibility |
| --- | --- |
| `Planner App` | MVC pages, browser scripts/styles and authenticated API clients |
| `Planner.Api` | HTTP endpoints, authentication boundary and background coordination |
| `Planner.Business` | Planning, recurrence, habit and workout rules |
| `Planner.DataAccess` | SQL repositories and the configurable EF planning slice |
| `Planner.Identity` | Shared account/cookie configuration and demo lifecycle |
| `PlannerDb` | SQL Server 170 schema, procedures, permissions and owner policies |
| `Planner.Accounts` | Explicit local account administration |
| `Planner.DemoAdmin` | Dedicated demo database creation, provisioning and runtime checks |
| `Tests` | Executable assertions, browser checks and opt-in SQL acceptance |

Start with the [developer guide](docs/Developer-Onboarding.md) for diagrams, an edit-flow
walkthrough and a source map.

## Run a local demo

Requirements: Windows, .NET 10 SDK, SQL Server 2025/LocalDB, Visual Studio with SSDT SQL 170
support, SqlPackage and sqlcmd. Node 24, Python 3 and Chrome are used for verification.
`global.json` permits supported stable .NET 10 SDK feature bands.

```powershell
.\deploy\Prepare-DemoReview.ps1
```

This creates a new synthetic `Planner_Demo` database and refuses to replace an existing one.
Then follow the [two-process launch instructions](docs/Demo-samples-and-lifecycle-2026-12-02.md#local-preparation-and-launch).
They set process-local configuration and use ports 5187/5188. Existing personal accounts or
backups are not needed. Schema changes and account setup are explicit administrator operations;
normal application startup does not migrate a personal database.

For personal-account setup, see [ACCOUNT-SETUP.md](ACCOUNT-SETUP.md). Keep private connection
strings, certificates and deployment configuration outside Git and published app directories.
Tracked defaults contain only workstation LocalDB/development values.

## Verification

```powershell
.\scripts\Test-Portfolio.ps1 -Browser
.\deploy\Test-DemoReview.ps1
```

The first command builds the applications and admin tools, audits dependencies, executes the
database-independent assertion harnesses and runs real Razor/CSS/JS in Chrome. The second
creates a fresh `*_DemoTest` database for persisted SQL isolation, concurrency, rollback, expiry
and cleanup acceptance. It requires local SQL access and keeps its synthetic fixtures for review.

These tests are console assertion programs: **`dotnet test` alone does not execute them**.
The GitHub Actions workflow runs application/browser checks and builds the SQL schema; it does
not deploy or claim to have exercised SQL persistence. See the [verification record](docs/Repository-review-2026-12-02.md)
for actual results and limitations, including the remaining SQL, Ubuntu and device acceptance.

## Deployment

The intended public demo runs beside the personal planner on the existing Ubuntu VPS, with
separate services, users, SQL logins, database and protection keys. Only the demo website is
published; the API and database remain private.

- [Command-by-command demo deployment guide](deploy/demo/RUNBOOK.md)
- [Normal login and the separate demo subdomain](deploy/demo/LOGIN-INTEGRATION.md)
- [Hosting arrangement and budget](docs/Public-demo-hosting.md)
- [Demo behaviour, sample data and local review](docs/Demo-samples-and-lifecycle-2026-12-02.md)
- [Guided demo links](docs/Guided-demo-links.md)
- [Repository review and publication checklist](docs/Repository-review-2026-12-02.md)

Public release is pending review and explicit approval. The build workflow has no server
credentials or automatic publication step. The server needs current .NET/ASP.NET Core 10
security patches; demo services require at least 10.0.13 before starting.

The prepared shared entry keeps the normal account login at `kylesplanner.co.uk`, with **Try
demo** linking to `demo.kylesplanner.co.uk`. Normal and demo accounts retain separate databases,
runtime identities and login keys. The existing October persistent deployment needs a reviewed
data-preserving upgrade before this routing change; adding a demo link does not migrate it.

## Development approach

This project uses substantial AI-assisted implementation. My contribution includes defining
requirements, making product and UX decisions, manually testing workflows and directing
iterative fixes as well as making some fixes myself. Generated implementation and automated checks are part of the repository.

The [implementation history](docs/Implementation-history.md) preserves the earlier detailed
change notes. It is a historical record; current setup and acceptance are described above.
