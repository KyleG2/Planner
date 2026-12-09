# Disabled rehearsal-login status

This read-only check validates that the two named test SQL logins are disabled, can reach the
restricted application copy and no other online user database, and remain the only additional
copy owners. It also rechecks the copy's row-level-security policies, trust settings and selected
server-level access paths. It never enables a login or prints credentials or personal records.

It is a point-in-time prerequisite, not a substitute for an isolated process lifecycle, actual
authentication or safe handling of interruptions during a later interactive rehearsal.
