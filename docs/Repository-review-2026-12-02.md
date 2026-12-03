# Repository and release preparation, 2 December 2026

The app is prepared for repository review and a separate OVH demo deployment. No Git commit,
history rewrite, push, repository-visibility change, domain purchase, server installation or DNS
change was performed. The README's public description and AI-assistance statement are drafts
for Kyle to review.

## Repository findings

| Finding | Action prepared / remaining decision |
| --- | --- |
| The local Git root reports `C:\CODING PROJECTS`, above the Planner project | Do not publish that entire directory. A project-only source exporter is supplied. It includes current uncommitted work without changing the original Git repository. |
| Six IDE/publish settings are tracked | A project `.gitignore` excludes them going forward. The source export omits them. Existing tracked files/history are unchanged; ignoring a file does not remove it from history. |
| History includes an unrelated `vs_SSMS.exe` blob | Excluded from the Planner source copy. Review repository boundaries before retaining/filtering the old history. |
| Most current features are uncommitted in this workspace | The exporter includes eligible untracked source as well as tracked files. It is not based only on the old HEAD. |
| Prior README mixed onboarding with lengthy historical changes | Replaced with a concise app/architecture/setup/testing README; previous text preserved in `docs/Implementation-history.md`. |
| Transitive Pkcs 9.0.4/9.0.13 advisories | Added a shared 9.0.21 package override, retaining the 9.x API family. Local restore/build/package checks are rerun against the patched dependency. Ubuntu's runtime also needs its current security patches. |
| Existing deployment scripts target the private app and an older schema | Added a separate demo admin tool, release builder, protected configuration helper and two demo systemd units. Private deployment commands are not reused. |

Tracked files to exclude from a public source tree:

```text
Planner App/Planner App.csproj.user
Planner App/Properties/PublishProfiles/FolderProfile.pubxml
Planner App/Properties/PublishProfiles/FolderProfile.pubxml.user
Planner.Api/Planner.Api.csproj.user
Planner.slnLaunch.user
PlannerDb/PlannerDb.sqlproj.user
```

The focused audit reports paths/line numbers without printing secret values. It identified
these settings and password-like code/test strings requiring classification; it is not a
complete secret detector. Gitleaks 8.30.1 was obtained from its official release and its archive
SHA-256 checked against the published checksum. Its Git scan, with external diff/text conversion
disabled, reported **no leaks in eight scanned code commits** from the ten locally available
commits. A separate focused scan inspected **320 historical blobs**, with the large unrelated
installer flagged for manual review. These results cover local refs, not every remote-only or
unreachable object, issue, attachment, release or previously uploaded archive.

Any discovered real credential must be rotated before publication; removing a current file is
not sufficient. No real credential was identified by the completed scans so far. Human review
of the final public file list and GitHub's secret-scanning alerts remains necessary.

## Project-only source review copy

From the Planner directory:

```powershell
.\scripts\Export-PortfolioSource.ps1
```

This creates a new timestamped folder under `output`. It copies eligible current tracked and
untracked source, including `.github` build checks, and omits Git metadata, generated output,
IDE settings, backups, credential-file patterns and documentation screenshots/binary documents.
The original source, index, history and remotes remain intact. It refuses to overwrite a copy.
This is a **candidate for review**, not a guarantee that every file is suitable for publication.

A dedicated Planner repository containing that reviewed snapshot is the straightforward way
to avoid the unrelated parent repository. It starts a new history; it does not pretend to
preserve the old commits. If retaining history matters, use a separate clone and a reviewed
project-history filtering plan instead. Do not rewrite or force-push the original as a shortcut.

After reviewing the exported file list, switch to the **exported folder**, then:

```powershell
git init -b main
git rev-parse --show-toplevel
git status --short
git add --all
git diff --cached --stat
git diff --cached --check
git commit -m "Prepare Planner portfolio source"
```

`init` creates Git metadata only in this separate copy. Confirm `show-toplevel` names that exact
exported folder. `status` shows candidate files. `add` stages them there; the two `diff` commands
review the staged scope/whitespace. `commit` records the reviewed snapshot locally. Nothing
above sends files to GitHub. Create/push a dedicated private repository only after approving
the public description, file selection and scans, then review visibility before making it public.

For an existing **correctly scoped** repository, excluding the six settings can use narrowly
targeted `git rm --cached -- <path>` commands. That leaves the PC copies in place but stages their
removal from Git. It does not remove old copies from history. This was not applied automatically
to the broader parent repository.

Recommended GitHub setup after review:

- About text: "ASP.NET Core planner with reusable routines, habit tracking, workout logs and
  isolated, expiring interactive demos."
- Topics: `aspnet-core`, `csharp`, `sql-server`, `mvc`, `portfolio`.
- Add the actual live demo URL only after it has been tested and approved.
- Enable secret-scanning/push-protection features available for the repository and review alerts.
- Enable Actions and review the first run. Require the build check on changes to the main branch
  once it is green. The workflow runs on push/PR/manual dispatch; it has read-only repository
  permissions, no deployment credentials and no automatic server release.
- Dependabot configuration proposes NuGet/action updates weekly. Review and test upgrades.
- Decide whether to add a reuse license; none was selected on Kyle's behalf. Check the bundled
  third-party notices before publication.

## Build checks and honest acceptance boundaries

`scripts/Test-Portfolio.ps1 -Browser` is the local counterpart to `.github/workflows/build.yml`.
It builds the web/API/admin tools, treats NuGet audit/feed failures as build failures, executes
database-free assertion programs, Node checks, deployment-boundary checks and two Chrome suites.
The SQL model is built separately with Visual Studio SSDT. The workflow fails if SQL 170 tooling
is unavailable; it does not silently omit that check. It is prepared locally but has not run
on a GitHub-hosted runner yet.

`Tests/DayPlan` is an older database-backed integration harness and is deliberately excluded
from the database-free CI job. A trial run here stopped at the inaccessible LocalDB connection;
it did not complete persisted assertions. It needs its own correctly prepared test database.
The demo's fresh-database acceptance is `deploy/Test-DemoReview.ps1`.

Local validation completed:

| Check | Result |
| --- | --- |
| Application, account/private-admin and demo-admin builds | Passed; fresh restores with transitive NuGet audit and no reported advisories for these projects. |
| SQL 170 schema / release DACPAC | Release build passed with Visual Studio SSDT. |
| C# assertion harnesses | **633 checks passed**: 66 schedule, 57 entry, 37 workout, 56 historical-habit/draft/EF, 67 plan/account, 4 claim-owner, 28 production-configuration and 318 demo HTTP/sample/lifecycle checks. |
| Chrome | **218 checks passed**: 56 demo interface and 162 existing UI regressions. |
| Node browser/printing logic | **19 tests passed**. |
| Deployment boundaries | **7 Python tests passed**, including shared-runtime patch enforcement; the C# demo tool also rejected an ordinary database name before connecting. |
| Workflow/config syntax | Workflow and Dependabot YAML parsed; PowerShell and Python syntax checked. GitHub-hosted execution is pending. |
| Candidate source export | Created without modifying the original repository; Gitleaks directory scan reported **zero matching leaks**. Review the full file list before publication. |
| Demo release packaging | Built locally with a SHA-256 manifest; archive/manifest validation is recorded alongside the prepared bundle. No database export is included. |
| Persisted SQL / Linux services | **Pending**. The SQL executable builds, but this workspace cannot reach LocalDB. New server preparation/provisioning and systemd/Caddy behaviour have not been executed on Ubuntu. |
| Physical phone / second browser | **Pending**. Chrome phone-width emulation passed; prior Edge automation could not start its test transport. |

The source review copy and archive are preparation artifacts, not deployed or approved releases.
`Directory.Build.props` pins patched Pkcs 9.0.21; ongoing runtime/package updates still require
review. Published ASP.NET apps can use cryptography from the installed shared framework instead
of the NuGet DLL: both .NET/ASP.NET Core must be patched to at least 10.0.13. The new demo services
enforce this before starting. The PC currently has 10.0.12; it also needs a runtime update before
using a production preview. No machine-wide runtime update was performed here.
The narrower demo-only worker registration also prevents Identity-account background
jobs from repeatedly querying account tables that the demo runtime does not need to read.

## What Kyle must do before deployment

1. Review the README, exported source/public file list, repository/history choice and security
   findings. The new snapshot does not automatically change the existing GitHub repository.
2. Run `deploy/Test-DemoReview.ps1` from normal Windows PowerShell with working SQL access and
   retain its result. Review the local demo interactively.
3. Run the read-only OVH preflight in the [deployment walkthrough](../deploy/demo/RUNBOOK.md)
   and confirm actual Ubuntu/SQL versions, RAM, listeners, private routing, backups and TLS.
4. Approve domain spending and the protected server preview. Rehearse separate credentials,
   permissions, real restricted-runtime SQL access, cleanup, service restart and resource use.
5. Review on a phone and another browser behind the preview gate. Approve public employer
   access before removing that gate and advertising the URL.

The [walkthrough](../deploy/demo/RUNBOOK.md) explains each PC/Ubuntu command, what it changes,
how to verify it and how to withdraw/roll back the demo independently of the personal app.

References: [Microsoft's Pkcs advisory](https://github.com/dotnet/runtime/security/advisories/GHSA-846f-f764-76mx),
[GitHub sensitive-data guidance](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/removing-sensitive-data-from-a-repository),
[GitHub secret scanning](https://docs.github.com/en/code-security/concepts/secret-security/secret-scanning),
[Gitleaks 8.30.1](https://github.com/gitleaks/gitleaks/releases/tag/v8.30.1).
