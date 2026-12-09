# Historical one-time operations

The dated staging, publishing, proxy, capacity and upgrade helpers in this repository record
the December 2026 maintenance work. They contain deployment-specific release names, hashes,
paths and assumptions. They are retained for review and reproducibility; they are not a current
runbook and must not be rerun unchanged. Some can restart services, change public access, copy
or publish backups, or alter database permissions. Review current state and authorisation before
creating a new procedure. Runtime credentials are supplied separately and do not belong here.

`Tests/MapCurrentIntegrityFixture.sql` and `Tests/RestoreCurrentIntegrityFixture.ps1` use
synthetic local fixtures. The passwords in that SQL file are fixture-only examples, not logins
for the deployed system. `tools/Planner.DemoCapacity` is an administrative inspection tool;
its connection string is supplied through a private environment variable.
