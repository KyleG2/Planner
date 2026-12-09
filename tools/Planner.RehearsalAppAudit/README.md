# Read-only application-copy access audit

This tool inspects metadata on a separate, restricted `Planner_Rehearsal_*_AppTest` copy using
the reviewed local administrator connection. It checks for unexpected database principals,
guest/public connection grants, incorrect app-user mappings and roles, selected excessive app
permissions, selected broad server grants to non-administrative logins or roles,
unexpected database ownership or owner-role memberships, and selected impersonation or control
grants on the app or administrative logins. It checks database trust, ownership chaining,
containment, selected server features and database security objects before copy-only owner
privileges are considered.
It never prints account or planner data and does not alter the database or its access mode.

A pass is a conservative prerequisite, not proof of complete SQL isolation, real login, effective
permissions or safe application hosting. A separately reviewed operation must check again at the
time access is changed, and must test actual allowed and denied logins before starting the app.
