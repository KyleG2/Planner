# Backup retention review — 9 December 2026

The review is a point-in-time dry run, not permission to delete. At 04:55 UTC the configured
OneDrive folder contained 54 encrypted archives; 20 encrypted archive files were present in the
local backup tree. Five archives had a recorded successful remote verification and a matching
local SHA-256. Fifty other archive names in the combined inventory did not have that
evidence, including an incomplete archive from the failed scheduled run. The dry-run planner
identified **no deletion candidates**.

These upgrade and immediate rollback archives are explicitly protected, independent of age:

- `planner-retained-20261208T152146Z-cba6f73b7e2e.tar.age`
- `planner-retained-20261208T195457Z-d1ef92e39ea3.tar.age`
- `planner-retained-20261208T211916Z-d87a3ee48107.tar.age`
- `planner-retained-20261209T042947Z-66d223c3ac7a.tar.age`

The final, later verified backup `planner-retained-20261209T045135Z-2ab57a23e9ee.tar.age` is
retained under the normal recent-backup policy. A checksum-verified encrypted copy was also
copied to the administrator's PC for transfer to offline storage.

The proposed future cleanup is limited to **receipt-verified encrypted archives**: keep all
local archives for seven UTC calendar days; keep all remote archives for 30 days, followed by
one recent archive per week for eight weeks and per month for 12 months. Overlapping selections
count once. Never automatically delete the protected archives, old archives without verification
evidence, failed-run artifacts, raw SQL backups, restricted restored databases or their files.
The old archives must not be marked verified solely because their filenames exist in OneDrive.

A fresh read-only review on 9 December found five receipt-backed archives, 50 unmatched or
unverified names and **zero proposed deletion operations**. An integrated rehearsal exercised
the approval gate and deletion adapter together on Linux with fictional files, including wrong
approval and changed-remote cases; it did not touch actual archives. It used a simulated remote,
not OneDrive, and did not exercise the production runner or concurrent changes. No cleanup was
installed or enabled. The remote verification/delete race still requires a safe resolution or
explicitly limited operational procedure before a real application.

`retention_inventory.py` prepares a read-only receipt and filename inventory, and
`retention_plan.py` calculates a dry run. `retention_executor.py` prepares exact actions and an
approval digest, checks two remote safety anchors and tests a fail-closed policy gate using a
synthetic adapter. `retention_adapter.py` adds targeted, reverified archive deletion operations;
it is tested only with synthetic files and is not installed or scheduled. The inventory records
past verification; it does not re-read remote bytes. A prepared, unscheduled runner holds the
backup lock and requires an exact approval digest. Independent production review, a safe
production-equivalent rehearsal and an exact candidate list are still
required before any automatic cleanup can be enabled. In particular, retention of raw
SQL backups and restored databases still needs a separate policy; those copies consume disk even
if old encrypted archives are eventually pruned. The hourly disk alert is the current safeguard.
