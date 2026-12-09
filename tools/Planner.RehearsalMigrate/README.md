# Restricted-copy migration rehearsal

This utility executes one pinned, copy-only migration inside a transaction against a
`RESTRICTED_USER` database named `Planner_Rehearsal_YYYYMMDD_HHMMSS_CopyTest`. It refuses the
live database name, nonlocal SQL connections, unrestricted targets and any migration file whose
SHA-256 does not match the reviewed rehearsal draft. The generated draft itself refuses the live
database name as a second boundary.

Inside the transaction it checks the current owner-isolation policies, compares the old tables'
row counts before and after, and compares an in-database SHA-256 digest of all account fields.
The digest and account values are never printed. It commits the test-copy transaction only after
the checks pass; failures roll back. Row-count and account checks do not prove every planner value
is unchanged, so representative workflows and a separate review remain necessary. A rehearsal
copy and its retained backup may contain personal data and must remain private on the VPS.

Use `PlannerDb/Scripts/BuildPersonalRehearsal.py` to generate the pinned copy-only script under
the ignored `tmp` directory. Changes to the generated script require review, updated pinned hash
and rerunning the synthetic tests. Nothing in these tools deploys or updates the live planner.
