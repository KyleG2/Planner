# Restricted restore rehearsal

This administrator-only utility takes a copy-only, checksum-verified SQL backup and restores it
to a **new** `Planner_Rehearsal_YYYYMMDD_HHMMSS_CopyTest` database with `RESTRICTED_USER`.
The backup and restored database are retained. The program has no migration or deletion action
and never uses `REPLACE` or `INIT`. It checks allocated source database size and requires space
for the backup, restore and a 2 GiB reserve; it also rejects unexpected database-owner members
and elevated application SQL logins before making a copy.

It reads the administrator connection from `PLANNER_ADMIN_CONNECTION` and accepts four arguments:
source database, new target database, new empty private backup directory, and existing data-file
directory. On Ubuntu it only accepts source `PlannerDb`, a verified local encrypted SQL
connection, a private directory beneath `/var/opt/mssql/backup/planner-rehearsals/`, and a private
data directory beneath `/var/opt/mssql/data/planner-rehearsals/`. On Windows it only accepts a
synthetic LocalDB source and target.

Before using this tool on a real backup, a separate reviewed server wrapper must check the live
release, SQL service, backup integrity, disk capacity and database-name/file collisions, create
the private backup directory for the SQL Server service, and hold the planner deployment lock.
The resulting backup and restored database contain private personal data; do not transfer them
off-server or print their contents. `RESTRICTED_USER` allows database owners, dbcreator and
sysadmin, so verify actual principals as well as database configuration. This tool has been tested
with synthetic LocalDB data only; Ubuntu and personal-backup acceptance remain outstanding.
