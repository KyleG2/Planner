# Restricted-copy role inspection

This read-only check accepts only a restricted `Planner_Rehearsal_*_CopyTest` database on the
reviewed local SQL Server connection. It checks that the existing website and API database users
have their expected database role memberships without granting them access to the restricted copy.
It never prints personal data, changes principals, or executes app procedures. The caller supplies
administrator credentials in a protected environment variable.

The inspection does not establish the effective permissions of the users, that either SQL login
can authenticate, that server-level permissions are safe, or that an actual account can sign in.
Those require separate acceptance in an isolated application environment.
