# Normal accounts and a separate temporary demo

On 8 December 2026 the reviewed personal upgrade and two-host integration were applied, then the
review gates were removed after resource, recovery and public acceptance checks. The original
configurations were retained. The owner confirmed personal sign-in, the main-domain login and the
demo link during protected review. The staging steps below are historical and must not be repeated
over the active configuration. See [public operations](PUBLIC-OPERATIONS-2026-12-08.md).

The agreed entry is `https://kylesplanner.co.uk/Account/Login`. Its normal sign-in form remains
available, with **Try demo** linking to `https://demo.kylesplanner.co.uk/Demo`. The demo landing
offers a link back to normal sign-in. No registration is added.

The protected routing example also redirects existing `kylesplanner.co.uk/Demo` landing and
feature links to the demo host, preserving the query string. Other paths, including the normal
sign-in form, continue to the personal website. Validate the example on the server before use.

| Host | Website | API | Data and keys |
| --- | --- | --- | --- |
| `kylesplanner.co.uk` | `planner-web`, loopback 5080 | Existing private API, loopback 7443 | Existing persistent database and `/var/lib/planner/keys` |
| `demo.kylesplanner.co.uk` | `planner-demo-web`, loopback 5081 | Demo API, loopback 7188 | `Planner_Demo` and `/var/lib/planner-demo/keys` |

The services keep separate OS users, SQL identities and certificate/key directories. Cookies
remain host-only. The demo application discriminator also prevents a normal ticket being used
as a demo ticket. Existing Tailscale access can continue alongside the public login.

## Persistent application upgrade comes first

The reported persistent deployment is `planner-day-plan-review-20261011`, with schema fingerprint
`c6c2526b5bfea9d434787abf82d79d2fe954d221cd06dedde4ed59c9a19577c5`. The December demo is a newer
application/schema. Establishing a shared entry does not prove that the old persistent database
supports the new API.

Prepare a data-preserving upgrade from that actual schema and rehearse it on an isolated restored
copy, including account sign-in and owner-scoped data preservation. Include all later schema
changes; the interval-only November migration does not cover the complete current application.
The updated private maintenance utility checks the current 32 owner tables and all three
isolation policies. Its checks target the new schema; continue using the installed October
release's maintenance utility for the old database and its backups until migration. Rehearse
the new utility and its checks on the restored copy as part of that upgrade.
The SQL-only security harness can also exercise the current schema on an isolated synthetic
LocalDB fixture: run `dotnet run --project Tests/DeploymentSecurity -- Planner_Acceptance_YYYYMMDD_HHMMSS_DemoTest` with the actual fixture name. It uses transactions to undo each deliberate
policy alteration. This synthetic test does not replace the restored-copy rehearsal.
Keep the existing personal deployment running while this rehearsal is prepared. The private
installer already refuses a changed schema without an explicit migration; retain that guard.

This change does not include or claim a completed persistent-data migration. The same-schema demo
UI update can be reviewed separately using the existing demo update procedure.

## Stage URL/host configuration without applying it

From a newly extracted demo release, run on Ubuntu:

```bash
sudo python3 "$DEMO_DIR/ops/prepare_login_portal.py"
```

The helper reads the protected current configurations and writes three root-only proposals under
`/etc/planner-demo/login-preview`. It refuses an existing proposal directory, requires separate
normal/demo databases, preserves database credentials, endpoints and keys, and never restarts
services or changes live files. Review the proposed non-secret fields locally on the server:

- Normal website: `PlannerDemo:Enabled=false`, `PlannerDemo:EntryUrl=https://demo.kylesplanner.co.uk/Demo`.
- Both demo hosts: `PlannerDemo:SignInUrl=https://kylesplanner.co.uk/Account/Login`.
- Normal AllowedHosts gains the main domain; demo AllowedHosts gains the demo subdomain.

Keep the proposals outside Git: they contain copies of the existing private configuration.

## Switch the protected preview after upgrade acceptance

1. Add an A record for `demo` pointing to `51.68.213.0`. Keep the existing main/www records.
2. Complete the persistent application's reviewed upgrade and confirm its original data/sign-in.
3. Install the reviewed proposal files with the same service groups and restricted file modes:

```bash
sudo install -o root -g planner-web -m 0640 /etc/planner-demo/login-preview/normal-web.private.json /etc/planner/web.json
sudo install -o root -g planner-demo-web -m 0640 /etc/planner-demo/login-preview/demo-web.private.json /etc/planner-demo/web.private.json
sudo install -o root -g planner-demo-api -m 0640 /etc/planner-demo/login-preview/demo-api.private.json /etc/planner-demo/api.private.json
sudo systemctl restart planner-web planner-demo-api planner-demo-web
```

4. Use `Caddyfile.integrated.example`, replacing the public IP and both review-password hash
   placeholders. Preserve a copy of the current Caddyfile and validate before restarting Caddy.
   Both public hosts remain protected during review.
5. Confirm the main site shows **Welcome back**, persistent sign-in retains existing planner data,
   and **Try demo** opens the separate demo host. Moving the demo address starts a fresh temporary
   visitor session on that new host.
6. Test normal and private browser windows, demo restart/end/expiry, shared-cookie rejection and
   the persisted SQL acceptance suite. Remove the review gates only after Kyle's final review.

Public APIs and SQL remain on loopback; the Caddy template publishes only the two websites.
