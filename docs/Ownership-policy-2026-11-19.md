# Ownership referential-integrity policy

K003 review, 19 November 2026. Account identity and planning ownership are separate invariants.

An owner foreign key prevents a planning row naming an account that does not exist. Row-level security and authenticated owner resolution prevent one valid account accessing another valid account's rows. Keep both if a foreign key is added.

Current development configuration uses the planning LocalDB target for account storage unless PlannerIdentity explicitly overrides it. Production supports separate account/planning connection strings, so a same-database FK cannot be assumed for every deployment. LocalDB cannot be inspected from this session; no orphan-count result is claimed.

Proposed simplest same-database policy: OwnerId references Identity.AspNetUsers.Id with NO ACTION on deletion, never cascading deletion of plans, logs or history. Disable accounts rather than deleting their account row. Retain their private records while disabled. Purging data/account would be a separate explicit administrator operation after backup, with an agreed retention policy. No automatic retention deadline or destructive purge is introduced.

For separate databases, a SQL foreign key is unavailable. Account administration must check planning ownership and prevent account removal until an explicit data-retention decision is carried out. Existing SQL owner predicates remain mandatory.

Run PlannerDb/Tests/AuditOwnerIntegrity.sql with administrator read access against an isolated restored copy of the intended planning database. Disable owner policies only on that test copy first; the read-only audit refuses to report potentially misleading zero counts through active row filtering. It never disables security itself. Inspect deployment connection targets before proposing a constraint migration. This review supplies the policy and audit, but the live orphan audit and a specific FK migration remain unverified; it does not authorise deleting unknown owners.
