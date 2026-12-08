# Disabled, copy-only rehearsal SQL logins

This tool creates two new disabled SQL logins and maps them as `db_owner` **only within a
restricted `Planner_Rehearsal_*_AppTest` copy**. The owner role is needed for SQL Server's
`RESTRICTED_USER` mode; these credentials are therefore more powerful inside that disposable test
copy than normal app credentials. They must never be used for the live planner or exposed to a
public service. The tool validates the copied row-level security policies, creates and disables
both logins atomically, checks that database trust and cross-database chaining are off, rejects
selected server features and security objects that need separate review, and checks their access
against every online user database. After creation it rechecks their disabled state, scope, owner
membership, isolation policies and prerequisites. It never enables or deletes them, starts
services, or accepts a live database name. Passwords are supplied only in
protected environment variables and never printed.

Windows tests are limited to a separately named `PlannerRehearsalFixture_YYYYMMDD` LocalDB
instance; they cannot create server logins in the user's normal LocalDB instance.

This is not a complete sign-in rehearsal. A verified root-only wrapper must run the conservative
server audit immediately before creation, generate and protect separate credentials, hold the
deployment lock, and retain all outputs. Before any login is enabled, a separate reviewed lifecycle
must verify scope again, isolate loopback services and ensure both logins are disabled after failure,
timeout, shutdown and reboot. Actual sign-in and normal least-privilege production permissions
remain separate acceptance checks.
