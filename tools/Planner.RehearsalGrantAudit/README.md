# Restricted-copy grant audit

This read-only tool checks selected explicit grants and denials, original application role
memberships, and owner-security policies on a restricted migrated rehearsal copy. It accepts only
reviewed local SQL connections and fixed-format copy names. It does not print planner records or
account values and does not alter users, permissions, data or the database access mode.

The checks are a metadata audit. They do not evaluate every possible permission, prove effective
permissions under impersonation, authenticate using the production SQL logins, or establish that
all application workflows work with those logins. The separate browser rehearsal used elevated
copy-only logins, so least-privilege application acceptance remains necessary before rollout.
