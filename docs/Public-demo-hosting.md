# Public demo on Kyle's existing OVH server

Updated 3 December 2026: **kylesplanner.co.uk** is registered and the protected demo preview
is running. The existing OVH Ubuntu VPS has 4 vCPUs and 8 GB RAM. The budget ceiling remains
**GBP 20/month total**, including the domain's annual cost spread over a year.

The agreed next entry is normal account sign-in at `kylesplanner.co.uk`, with **Try demo**
opening `demo.kylesplanner.co.uk`. This routing is prepared separately from the existing
October persistent application upgrade; see [login integration](../deploy/demo/LOGIN-INTEGRATION.md).

## Recommended arrangement

Keep **one VPS** initially. Host two installations of the same source, with distinct services,
configuration, operating-system users, SQL logins, databases and protection-key directories.
Demo visitors share the running public installation. Each gets a separate temporary owner and
its own seeded rows; a new server or application process is not created per visitor.

```mermaid
flowchart TB
    Visitors["Users and employers"] --> HTTPS["Public HTTPS router"]
    Kyle["Existing Tailscale access"] --> Personal["Persistent website and API"]
    subgraph VPS["One OVH Ubuntu VPS"]
        HTTPS --> Personal
        HTTPS --> Demo["Temporary demo website and API"]
        Demo --> DemoDB["Planner_Demo database"]
        Personal --> PersonalDB["Persistent planner database"]
    end
```

One SQL Server instance can hold both databases. SQL logins must be limited to their intended
database. The public demo's processes must not receive the personal database credentials or
personal key files. This gives sensible separation for a small portfolio deployment, while both
installations still share the VPS's availability and resources.

| Address/component | Purpose | Publicly reachable? |
| --- | --- | --- |
| `kylesplanner.co.uk` | Normal sign-in and a Try demo link | Planned public HTTPS entry after upgrade review |
| `demo.kylesplanner.co.uk` | Temporary employer demo | Planned public HTTPS demo host |
| `www.kylesplanner.co.uk` | Redirect to the main address | Yes |
| Existing private Tailscale address | Kyle's personal planner | Existing private access |
| Demo API | Website-to-API calls on a separate local TLS port | No |
| Personal API | Existing personal website-to-API calls | No |
| SQL Server | Two independent planning/account stores | No |

Normal and demo pages use separate hostnames because the application uses root-relative routes.
Each host retains host-only cookies and independent login keys. The current protected preview
can remain at the main domain until the persistent upgrade and the final routing switch pass review.

## Domain and HTTPS routing

Point the domain's A record at the VPS's public IPv4 address once release is approved. Add an
AAAA record only after the IPv6 route has been checked. A reverse proxy such as **Caddy** can
obtain/renew HTTPS certificates and forward requests to the demo website on loopback. Only the
public website's routes are exposed. The API and SQL ports remain private.

The [Caddy example](../deploy/demo/Caddyfile.example) is a review template requiring the real
public IP and domain ownership. It binds the public IP explicitly so the existing private
Tailscale HTTPS route can be retained. The VPS/firewall/bind arrangement must be rehearsed on
the actual server before enabling it.

The demo website now supports `PlannerHosting:BehindReverseProxy=true` for this route. It trusts
forwarded scheme/IP headers only from a single loopback hop, preserving the existing Tailscale
option and refusing arbitrary external forwarded headers. Set the public hostname explicitly in
AllowedHosts and use separate verified local HTTPS for website-to-API requests.

Tailscale **Funnel** does not provide arbitrary custom-domain HTTPS: its documented hostname
restriction is the tailnet's `ts.net` domain. Keeping private Tailscale access and adding the
public HTTPS router avoids relying on a CNAME to Funnel for the branded domain.

Sources: [Caddy HTTPS](https://caddyserver.com/docs/automatic-https),
[Caddy reverse proxy](https://caddyserver.com/docs/quick-starts/reverse-proxy),
[Tailscale Funnel](https://tailscale.com/docs/features/tailscale-funnel).

## Capacity and cost

Treat **8 GB as a reasonable starting estimate for light portfolio traffic**, subject to measuring
the actual machine. It is not a load-test result. SQL Server on Linux requires at least 2 GB just
to start, so the server must also have headroom for Ubuntu, both pairs of .NET services, the proxy
and database working memory. Apply separate demo service resource limits after measuring baseline
usage, so a burst of demo traffic cannot monopolize the private planner's resources.

First confirm the plan/RAM in the OVH Control Panel, or run these read-only commands on Ubuntu:

```bash
free -h
df -h /
systemctl show planner-web planner-api mssql-server -p ActiveState -p MemoryCurrent -p MemoryPeak
```

Keep the current approximately £8/month hosting initially and add the chosen domain's annual
cost. Keep the remaining budget for backups or an upgrade if tests show insufficient memory,
CPU or disk space. There is no reason to pay for a second hosting provider before establishing
that the existing server is insufficient. Confirm whether the current £8 includes VAT and any
backup add-ons when checking the account total.

OVH supports eligible VPS resource upgrades from the Control Panel, subject to the range/model
and available capacity. An in-place VPS upgrade is the first alternative if needed. A second
server becomes useful when stronger machine-level separation, independent availability or real
traffic justifies its recurring cost. Retain and rehearse the existing encrypted off-server
backup/restore approach for the private data; the public demo should be disposable.

Sources: [SQL Linux requirements](https://learn.microsoft.com/en-us/sql/linux/install-upgrade/setup?view=sql-server-ver17),
[OVH resource upgrades](https://docs.ovhcloud.com/en/guides/bare-metal-cloud/virtual-private-servers/upgrade-resources).

## Work before public release

Confirm the server resources and create the separate demo service users/configuration/database.
Use dedicated demo SQL logins `PlannerDemoWeb` and `PlannerDemoApi`. The new `Planner.DemoAdmin`
and `deploy/demo/demo_server.py` prepare those identities and check the current demo schema,
without using the private utility's older schema assumptions or private login names. Follow
the [command-by-command deployment guide](../deploy/demo/RUNBOOK.md). These helpers are prepared
for review; their real Ubuntu/SQL execution still requires rehearsal.

Then rehearse domain/proxy/TLS routing, separate protection keys, backups, simultaneous visitors,
expiry/restart/logout, cleanup after a process restart and resource limits. Resolve the recorded
package/runtime advisories and run the persisted demo SQL acceptance tests. The recorded Pkcs
dependency has been pinned to patched 9.0.21; current checks are recorded in the repository review.
Publication follows Kyle's
review; this document and proxy example do not change DNS, open ports or start services.
