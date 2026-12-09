# Restricted rehearsal baseline integrity

This read-only audit runs SQL Server `DBCC CHECKDB` and checks selected original schema and owner
policy metadata on a separately restored, restricted pre-upgrade baseline or fresh copy. It refuses production
database names and remote SQL connections. The result applies only to the specific retained copy;
it does not prove that a newer backup, an off-server archive or a future restore will be recoverable.
