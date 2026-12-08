# Restricted application-rehearsal copy

This prepares a third, separately named `Planner_Rehearsal_*_AppTest` database from an already
migrated, restricted `*_CopyTest` rehearsal database. The source must itself be restricted, the
new target and private backup/data directories must not exist or contain files, and an app login
must not be elevated. The checksum-verified backup and restored `RESTRICTED_USER` database are
retained. The program has no operation to open the database for app access, start services,
delete a database, or contact the live `PlannerDb` as its source.

Linux requires a separately reviewed privileged wrapper to create SQL-owned private directories,
verify the published tool, protect credentials, hold the deployment lock and check resources. The
new copy still contains personal data and is not yet suitable for an application login: an
independently reviewed isolation and access procedure is required first.
