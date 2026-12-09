# Rehearsal SQL-login shutdown guard

The `pin` action checks that the two copy-only rehearsal logins are disabled and correctly scoped,
then emits hashes of their SQL Server SIDs for a privileged wrapper to store privately. The
`disable` action requires those hashes, disables only matching test logins, and reports failure
if either login cannot be verified or any of its SQL sessions remain. It never enables a login,
kills a session, deletes data, or accepts the live database name.

This binary alone is not a shutdown system. The companion draft installer and shutdown wrapper
must securely pin the identities, stop only the isolated app processes, invoke the guard with
protected configuration and retry failures. A separately verified timer and application launcher
are still required before either login is enabled.
