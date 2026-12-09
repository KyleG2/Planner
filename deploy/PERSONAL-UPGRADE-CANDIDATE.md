# Personal Planner upgrade candidate

This document records preparation and evidence. The review and rehearsal sections below describe
the work leading up to the live upgrade; they are retained as historical context.

## 8 December upgrade result

The personal release was upgraded to `planner-personal-retained-20261208-review3` after a fresh
copy-only backup was restored to a restricted database, checked, encrypted and verified in the
authorized OneDrive backup folder. The SQL migration, application health checks and real website
and API runtime-permission checks passed. The owner confirmed that their personal planner and
routines load. The protected main login and separate demo hosts were then integrated; the owner
confirmed that the main login, demo link and personal sign-in work. The review gates were later
removed after resource safeguards and anonymous public demo checks passed. Previous releases,
backup artifacts and proxy/configuration rollback records were retained.

The active backup timer now calls the retaining workflow in the new release. The first scheduled
run failed; the corrected workflow and successful fresh backup are recorded in the public operations
note. Each run retains a SQL backup and a
restricted restore as well as an encrypted archive, so free space must be monitored and a future
retention policy agreed before storage pressure develops.

## Versions and scope

- The last checked personal release is `planner-day-plan-review-20261011`, whose recorded schema
  fingerprint is `c6c2526b5bfea9d434787abf82d79d2fe954d221cd06dedde4ed59c9a19577c5`.
- The protected demo's tested release is `planner-demo-feedback-20261207-review4`, whose schema
  fingerprint is `c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1`.
- The fingerprints describe release source files; they do not by themselves prove every object in
  the running database matches that source. Recheck the live state at the time of any upgrade.
- Do not publish the current DACPAC over the existing personal database: the SQL project does not
  fully represent the existing Identity schema and an automatic comparison can remove objects.

## Candidate and rehearsals

`PlannerDb/Scripts/BuildPersonalUpgradeCandidate.py` generates an ignored, review-only SQL file
from the exact pinned copy-only migration that was tested against the server's restored rehearsal
copy. It changes only the script's label and target database guard. It does not connect to SQL or
run the candidate. On 8 December 2026 the generated candidate had SHA-256
`ea686e18144ad41bc2709ee9d622b2642567ccdf2dd44c274e46b8f2d06657a7`.

The retained server copy `Planner_Rehearsal_20261208_013709_CopyTest` passed migration, owner-policy,
account and existing-row checks; a separately restored baseline comparison found the original
covered planner and account values matched. These copies and their backups contain private data and
must remain restricted on the VPS. Selected original runtime grants, denials and role memberships
also passed a later read-only metadata audit; that audit did not establish effective permissions.
The separately restored pre-upgrade server baseline also passed `DBCC CHECKDB` and selected original
owner-policy metadata checks. That result applies to this retained restore, not to any newer backup.

On the dedicated fictional LocalDB instance, the matching limited web and API users were impersonated
against synthetic data. Representative planner and schedule procedures, website read denials and
owner-isolation checks passed. The fixture was returned to restricted mode and the API test
transaction was rolled back. The manual check is in `Tests/FictionalRuntimePermissions`; it is tied
to the named fictional instance and fixture and is not part of normal CI. This strengthens confidence
in the permission definitions but does not test the actual production users against the server copy.

A further local test in `Tests/ProductionPermissionApp` ran the actual web and API hosts using
separate fictional SQL logins mapped to the limited website and API database users. A fictional
account signed in, loaded its routines and calendar, and created and read a draft; another fictional
owner's routine was not exposed. The hosts were stopped, the fictional logins disabled and the test
database restricted afterward. It used a development environment and fictional data, so it does not
replace final production configuration or live-account acceptance.

On the dedicated fictional LocalDB instance, the candidate ran in a transaction on a separate
synthetic database named `PlannerDb`. Fictional account, owner-record and policy checks passed.
The fictional pre-upgrade backup was also restored to a *different* restricted database, where
`DBCC CHECKDB`, old-schema, account and owner-record checks passed. Both fictional databases and
their backup were retained. This does not prove the live VPS's current backup can be recovered.

An actual browser login and planner load succeeded on a separate restricted server app copy, with
temporary copy-only logins. Those logins were members of `db_owner` on that copy because SQL Server
restricted mode otherwise prevents application access. The login rehearsal therefore does not prove
the app works with the production users' more limited permissions.

The candidate replaces the owner security policy within the migration transaction and validates
the resulting policies before the transaction commits. The personal services must not be using the
database during an actual migration. A transaction failure must leave the services stopped until
the database state is inspected; do not assume a failed switch or interrupted SQL session rolled
back successfully without checking.

## Work still required before any live change

1. Independently review the candidate against the current live schema, including its permissions,
   identity preservation, owner isolation and compatibility with the selected application release.
   Rerun the copy rehearsal if the schema or candidate changes.
2. Complete representative app and SQL checks with the production-equivalent limited permissions;
   the metadata audit and elevated-copy browser check are not substitutes for that acceptance.
3. The candidate release now includes a retaining **pre-upgrade** backup workflow. For the reviewed
   October release/schema, the deployment path stops the personal services, creates a new SQL backup
   and restricted restore, checks `CHECKDB` and the original owner policy, inventories the restore,
   streams the database and recovery files through `age`, uploads to the configured remote and checks
   the remote bytes and local receipt before running the migration. A failure attempts to restart the
   old services before any migration. The raw backup, restricted restore, encrypted archive and receipt are retained.
   The sequencing and failures have synthetic tests; the complete new orchestration has not yet been
   executed end-to-end on the VPS with a fresh live backup. It cannot reuse the snapshot in step 4.

   The upgraded release now routes scheduled backups through the retaining workflow. A real
   pre-upgrade backup and restore passed during the live upgrade; the upgraded-schema scheduled
   path passed synthetic checks. Its first timed run failed; see the public operations note for
   the subsequent fix and successful fresh backup.
4. The 8 December 15:09 UTC snapshot was restored to a new restricted server database and passed
   `CHECKDB` and owner-policy checks. Its encrypted archive was uploaded to the configured OneDrive
   backup folder with owner approval, and its off-server bytes matched the retained local archive.
   The original SQL backup, restore, encrypted archive and verification receipt were retained.
   The owner’s local recovery key subsequently decrypted and authenticated a checksum-matching copy
   of the encrypted archive; the streamed SQL backup hash matched the backup already restored and
   checked on the VPS. No decrypted files were written and the key was not displayed or uploaded.
   This links the tests by checksums; it was not a separate restore of the downloaded archive.
   Before an actual change, obtain a fresh, checksum-verified backup, confirm its
   off-server copy and rehearse restoration into a separate database. Preserve the old release and
   backup. The `last-backup.json` record alone is not proof of a successful current restore.
5. Prepare and test the login/demo routing and configuration, verify the demo remains separate from
   personal data, and establish account-specific billing and resource safeguards before public access.
6. Plan downtime and a recovery decision. Restoring an older backup over an active database can
   discard changes made after that backup; retain the current database and obtain explicit approval
   for any destructive replacement or deletion. Reverting application files alone is not a safe
   database rollback after a schema change.

The public launch is described in `deploy/demo/PUBLIC-OPERATIONS-2026-12-08.md`.
