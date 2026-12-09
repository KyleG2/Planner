# Fictional app test with limited SQL roles

This manual Windows-only integration test is tied to the dedicated synthetic LocalDB instance and
fixed fictional databases named in the scripts. It clones an existing migrated fictional fixture,
maps its `PlannerWeb` and `PlannerApi` users to separate fictional SQL logins, and runs the real
web and API hosts using those non-admin roles. The test signs in a fictional account, checks its
routine and calendar, checks another owner's routine is not exposed, and creates and reads a
fictional draft. The test credentials and account password are intentionally fictional.

The runner briefly opens the synthetic database for its fake logins, and stops the hosts, disables
the fake logins and returns that fixture to restricted mode in its shutdown path. It retains test
files and databases. It is not run in CI because the pre-existing LocalDB fixture is required.

This checks production-equivalent role memberships and selected effective permissions against
synthetic data. It does not prove every permission or workflow on the actual server copy, nor does
it replace testing the final release and recovery plan before a live upgrade.
