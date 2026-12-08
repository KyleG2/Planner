# Short-lived rehearsal SQL authentication probe

After an independent root wrapper verifies an enabled reboot guard and active expiry timer, this
tool temporarily enables the two pinned, copy-only test logins. On Linux it authenticates to the
restricted app copy, checks ownerless row isolation, and verifies that attempts to connect to the
personal and demo databases are denied. It then disables both logins in a `finally` block and
rechecks their scope and the copied security policy. It never starts the application or accepts a
live database as its target. Windows tests use only impersonation on a dedicated synthetic LocalDB
instance and do not establish real SQL-password authentication.
The Windows-only synthetic failure hook tests that both logins are disabled when a failure occurs
after enabling; it is ignored on Linux.

The wrapper must still start the already-installed shutdown guard on every exit or interruption,
and must verify the timer's actual target and the reboot guard's unit before invoking this tool.
An expiry timer and reboot recovery remain necessary because a killed process cannot run `finally`.
