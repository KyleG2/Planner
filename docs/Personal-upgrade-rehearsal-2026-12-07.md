# Personal planner upgrade rehearsal

Status: **personal-data copy rehearsal passed initial checks; no production migration has been finalized or applied**.
The protected demo and the personal planner remain separate deployments and databases.

The installed personal release reports schema fingerprint
`c6c2526b5bfea9d434787abf82d79d2fe954d221cd06dedde4ed59c9a19577c5`.
A protected schema-only snapshot was compared offline against the current SQL project. The
project does not contain the separately managed Identity schema or server-specific database
users: a generic schema synchronization reports those objects as removals. Never apply that
comparison or a generated synchronization script to the personal database.

The shared planning tables have no missing columns in the current model. The observed table
column additions are nullable scheduling and interval fields and date override fields. The
current model also introduces history, draft and demo tables and changes procedures, security
policies and permissions. This inventory is not proof that existing data satisfies all new
constraints or that the account and runtime configuration is compatible.

A new isolated LocalDB database was initialized from the old **schema only**, excluding
server-specific users and permissions. It contained no personal table rows. Two fictitious
accounts and sample routines and entries were added. A draft upgrade was first executed in a
transaction and rolled back; the old 25-table owner policy and synthetic accounts remained.
The same draft was then run through the transactional maintenance utility. It completed with
the new 32-table isolation checks. Both synthetic accounts and their sample records survived;
cross-owner reads and writes and reads without an owner were blocked. A restricted synthetic
API principal successfully invoked representative day-plan, schedule and workout procedures.
After migration, fictitious passwords were set for both synthetic accounts. Temporary local
web and API hosts then accepted both logins, showed the demo link and returned only each
account's own routines; the hosts were stopped afterward. Because the passwords were set
afterward, that first test did not establish that existing password hashes survive migration.
In a second synthetic rehearsal, both passwords were set before running the revised
copy-only script; their password-hash and security-stamp digests remained identical, and both
accounts subsequently signed in to temporary local web/API hosts and saw separate routines.
The test database and all rehearsal artifacts were retained.

The copy preparation utility (`tools/Planner.RehearsalRestore`) has additionally created and
checksum-verified a synthetic backup, restored it to a new database with `RESTRICTED_USER`, and
retained both. The copy-only migration utility (`tools/Planner.RehearsalMigrate`) then verified
the migration checksum, ran it transactionally on that restricted synthetic copy, and checked
that the existing planning/Identity table row counts, account data digest and owner isolation
remained intact. It refuses the live database name, unrestricted copies and changed scripts.
Both fictitious accounts subsequently signed in through temporary local application hosts.

On 8 December, the copy-only tools also completed on the VPS against a newly created, restricted
copy of the personal database. The retained backup passed SQL checksum verification, and the
copy's migration passed owner-policy, existing-table row-count and account-field digest checks.
A separate restricted baseline was restored from the same backup, and a binary comparison of
the original Planning and Identity columns passed across all covered tables and owners, with
coverage checked against physical row counts. The existing website and API database role
memberships also passed a read-only inspection; that inspection does not establish effective
permissions or SQL login authentication. The comparison does not cover newly added columns or
tables. The live database and services were not migrated or reconfigured. Actual-account sign-in
and representative workflows on the upgraded application remain separate acceptance work.

The draft is not a deployable migration. Before considering a live upgrade:

1. Review the reproducible copy-only rehearsal generator at
   `PlannerDb/Scripts/BuildPersonalRehearsal.py`. Its output refuses the live `PlannerDb` name;
   it is not a production migration. Review source checks, dependency ordering, per-table
   isolation validation and permissions. The draft replaces a schema-bound security predicate
   and its policy within one transaction; the production services must be stopped for an eventual
   live upgrade, and that transition needs independent review.
2. Complete acceptance against the isolated restored copy of the **actual personal database**.
   The existing Planning and Identity values, owner coverage, account digest and owner-policy
   checks passed; validate application permissions and representative workflows, and verify
   real-account sign-in without disclosing credentials.
3. Test the final program package and full protected login-to-demo routing, including rollback and
   the existing Tailscale route. Confirm live resource protections before removing the demo gate.

The existing personal installer must not be invoked as-is while the instruction to retain files
and backups applies. Its backup routine removes local archives beyond its retention count, deletes
temporary backup files, and drops the restored drill database; a successful deployment also
removes its pending-migration marker. Review and prepare a retain-only
deployment path before a live upgrade; do not assume that the ordinary installer preserves all
existing artifacts. The scheduled backup service is independent of this rehearsal.

The restored-copy rehearsal has not yet established application acceptance. A failed or
incomplete rehearsal should leave its files and databases in place for review.

For a future private login rehearsal, the existing restricted copy must stay intact. The
`deploy/rehearsal/login_config.py` configuration builder accepts only a separately named AppTest
database, explicitly directs both planning and identity connections to that copy, uses a separate
key ring, uses separately named rehearsal SQL logins, and binds the application hosts to loopback.
`Planner.RehearsalConfigCheck` separately
parses the SQL connection strings and rejects a live database, differing account connection,
unexpected listener or key path. A draft process command clears inherited environment variables
and pins the reviewed release path; it still needs process sandbox and lifecycle enforcement.
The builder performs no I/O
and is not a runnable server setup. `tools/Planner.RehearsalAppCopy` prepares a retained backup
and a separate restricted AppTest copy from the migrated rehearsal, without accessing the live
database. Its synthetic restore, integrity and existing-target rejection checks have passed. A
personal AppTest copy was later created on the VPS and remains restricted; no app access has
been enabled. SQL-access isolation, loaded-configuration and environment verification, proxy,
process lifecycle and protected credential handling are still required. A synthetic Chrome check
confirmed that a secure cookie is returned on `http://localhost`; that does not prove the complete
SSH-tunnelled sign-in flow or any personal account login.

On a fictitious LocalDB AppTest copy only, temporarily allowing connections demonstrated that
the synthetic web and API logins could connect, an unrelated synthetic login could not, and the
website/API permissions and ownerless row filtering behaved as expected. The copy was returned
to restricted mode after each test. SQL Server does not allow its access-mode change to be wrapped
in a user transaction, so a separately reviewed recovery guard is required before any analogous
operation on the personal AppTest copy. No such operation has been performed on the VPS.

A separate synthetic test showed an alternative that keeps `RESTRICTED_USER` enabled: dedicated
disabled rehearsal SQL logins with `db_owner` only in the test copy. An isolated LocalDB fixture
confirmed that these test logins could reach that copy and not another user database; an enabled
guest grant on the other fixture correctly caused failure while both logins stayed disabled. The
owner role is more powerful than a normal application login and is acceptable only in the isolated
copy. Two such logins have since been created on the VPS, verified disabled and scoped to the
restricted app copy; no app services have been started. Safe enable/disable and process-lifecycle
handling remain unfinished.

`Planner.RehearsalLoginGuard` can pin hashes of the two disabled login identities and disable only
those matching identities; it reports failure if a test SQL session remains. The draft shutdown
wrapper stops only specifically named rehearsal units with matching descriptions. Both were tested
locally with fictitious logins, but a reviewed time limit, reboot guard and isolated app launcher
must be installed and verified before either real rehearsal login is enabled.
