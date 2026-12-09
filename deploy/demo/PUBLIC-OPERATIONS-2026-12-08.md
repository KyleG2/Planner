# Public Planner operations — 8 December 2026

The normal account login is at `https://kylesplanner.co.uk/Account/Login` and the separate
temporary demo is at `https://demo.kylesplanner.co.uk/Demo`. The review-password gates were
removed after public HTTPS, demo creation, login routing, resource and recovery checks. Normal
Planner accounts still require their own credentials. The API and SQL listeners remain on loopback.

The demo has a maximum of 20 active sessions, a 30-minute idle timeout and a two-hour absolute
lifetime. Its website limits traffic to 180 requests per IP per minute, 1,200 requests total per
minute and 32 concurrent requests. Limits reset on website restart and shared IPs share an
allowance. The demo proxy and website reject request bodies over 2 MiB; the main login proxy
rejects login bodies over 16 KiB. Demo web and API each have a one-core CPU quota, 512 MiB memory
throttle, 768 MiB hard memory ceiling and 256-task limit. These can make the demo temporarily
unavailable under heavy traffic; they are not a guarantee against every denial-of-service attack.

`Planner_Demo` uses SIMPLE recovery with data capped at 512 MiB and log at 256 MiB. It contains
temporary demo data and is distinct from the personal `PlannerDb`. The original demo database
settings and earlier release/proxy configurations were retained under the server's protected
operation records; do not discard them without a separate retention decision.

The pre-upgrade and post-upgrade personal database backups were separately restored and checked;
their encrypted archives were uploaded to the approved OneDrive folder and their bytes verified.
The first scheduled backup of the upgraded personal database is still due overnight. The retaining
backup keeps each SQL backup, restricted restore, encrypted archive and receipt. Monitor free disk
space and agree a retention policy before storage pressure develops; the process stops on low space
instead of deleting backups. No automatic disk-space notification has been configured.

On 8 December 2026, refreshed NuGet audits for the website, API and backup integrity tool reported
no vulnerable packages from the available sources. The local source and operation scripts remain
uncommitted in the current branch and should be reviewed and synchronised separately.

## 9 December follow-up

The first scheduled retaining backup failed because an archive input changed. The OneDrive
configuration's modification time coincided with the run; its OAuth token can refresh during
the remote-capacity check. The operations-only backup fix moves that check before capturing
the archive-source fingerprints. A fresh run then restored and checked a restricted copy,
encrypted the backup, uploaded it to the configured OneDrive folder and verified its bytes.
The earlier successful backups and failed run's artifacts were retained.

An hourly `planner-monitor.timer` checks the Planner and SQL filesystem free space, the last
backup service result and the age of the latest recorded verified backup. Warning and critical
thresholds are 20% and 10% free; a failed run or backup record older than 30 hours is critical.
Gmail delivery is configured separately under
`/etc/planner-monitor`, with an interactive app-password setup and a root-only configuration.
The mail credential and monitor state are outside the Planner backup inputs; recovery of these
alerts requires configuring the monitor again. One test message was received; a further test was
accepted by Gmail from a service with the same restrictions. A Gmail app password can give access to
the sending mailbox and must never be committed or printed.

The current retention implementation calculates a dry-run plan. It does not delete files or
databases. Keep the pre- and post-upgrade archives protected and review the exact cleanup set
before enabling any deletion. Older remote archives without matching verification evidence are
treated as unverified and retained for investigation.

Tailscale Serve reports the old website as tailnet-only, and its configuration does not enable
Funnel. Keep that route as a private fallback; the public site and server administration are
separate paths. Tailnet access depends on its configured members, devices and access rules.

The personal release `planner-personal-history-20261209-v1` adds an opt-in calendar estimate
for dates without captured history. Estimates use current routines, settings and available
date overrides; they are labelled, remain read-only and never replace recorded snapshots. They
do not reconstruct other plans or prove what happened. The update used the same schema and kept
the previous release and fresh checked backup. Sign-out, history services, accessibility and
the synthetic calendar browser checks passed; the owner can review the live experience later.
