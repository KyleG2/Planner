# Deploy the employer demo on the existing OVH VPS

Prepared 2 December 2026. This is a reviewed-command guide, not a record of a completed server
deployment. The public address will be **kylesplanner.co.uk**. Keep the total hosting/domain
cost within **GBP 20/month**. No purchase, server change, DNS edit or publication was made by
preparing these files.

There are three stages: local verification, a password-protected server preview, then public
employer access after Kyle's approval. The preview password is only for Kyle's review; the
finished employer demo needs no account or published shared password.

## What must be settled first

1. Review the README's project description and AI-assistance statement, and the
   [repository audit/publication plan](../../docs/Repository-review-2026-12-02.md).
2. Run local automated checks and the fresh-database SQL acceptance below. Inspect the sample
   planner, restart/end/expiry flow and failure recovery yourself.
3. Confirm the Ubuntu release, x64 architecture, actual RAM/disk, SQL Server version, existing
   private routing and free ports. The schema targets **SQL Server 2025 / SQL 170**. An older
   SQL instance must be assessed separately; this guide never upgrades it automatically.
4. Confirm that the personal planner has a verified, recoverable off-server backup. The demo
   is built from schema and synthetic data, never a copy of that backup.
5. Confirm the existing SQL certificate is trusted on Ubuntu and covers `localhost`. The demo
   uses validated SQL TLS and its own local API/protection certificates.
6. Approve the domain purchase/renewal price and server-preview changes before the server work.
   Approve open employer access only after the protected preview passes review.

Do not combine the private planner's installer, SQL logins or key directory with this demo.

| Component | Demo value |
| --- | --- |
| Programs | `/opt/planner-demo/releases/<release>` and `/opt/planner-demo/current` |
| Website/API services | `planner-demo-web`, `planner-demo-api` |
| OS users | `planner-demo-web`, `planner-demo-api`; shared demo-only `planner-demo-keys` group |
| Private configuration | `/etc/planner-demo/*.private.json` |
| Protected cookie keys | `/var/lib/planner-demo/keys` |
| SQL database | `Planner_Demo` |
| SQL runtime logins | `PlannerDemoWeb`, `PlannerDemoApi` |
| Website/API listeners | `127.0.0.1:5081` and TLS `127.0.0.1:7188` |
| Public listener | Caddy on the reviewed public interface, ports 80/443 |

## 1. Verify locally — PC PowerShell

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
.\scripts\Test-Portfolio.ps1 -Browser
# Persisted SQL acceptance runs on the VPS in step 6 if PC LocalDB is unavailable.
```

`Set-Location` selects the project. `Test-Portfolio` builds the C# hosts/admin tools, checks
transitive package advisories, executes assertion harnesses, Node/Python checks and real Chrome
UI checks. It does not need personal SQL data. The optional local `deploy/Test-DemoReview.ps1` creates a new timestamped
`*_DemoTest` database and tests actual isolation, concurrency, rollback, expiry and cleanup.
It retains synthetic fixtures and refuses to overwrite a database. A build alone does not run
those persisted tests. Resolve failures before continuing.

For interactive local launch, follow [the demo review guide](../../docs/Demo-samples-and-lifecycle-2026-12-02.md).
These commands work in your normal PowerShell account; Codex's SQL endpoint access is separate.

## 2. Inspect the server — PC PowerShell, read-only

Replace the placeholder with the same SSH destination you currently use. No passwords or
private keys need to be sent to Codex.

```powershell
$DemoHost = 'ubuntu@100.121.225.22'
$SshKey = Join-Path $env:USERPROFILE '.ssh\planner_vps'
scp -o IdentitiesOnly=yes -i $SshKey .\deploy\demo\demo_server.py "${DemoHost}:~/planner-demo-preflight.py"
ssh -o IdentitiesOnly=yes -i $SshKey $DemoHost 'python3 ~/planner-demo-preflight.py inspect'
```

`scp` copies only the read-only preflight helper to your home directory. `ssh` runs its
`inspect` action. The report shows Ubuntu/CPU architecture, RAM/disk, installed runtimes and
SQL package version, active services, interface addresses and listening TCP ports. It does not
change services, install software or alter the firewall. Review this output with Codex before
running server preparation. In particular, resolve a wildcard 80/443 listener or a collision
on 5081/7188 before adding the public route.

Keep the existing OVH plan initially if capacity and tests support it. Confirm the actual plan,
RAM, VAT and backup cost in OVH. Do not order a second VPS merely to create demo visitors.

## 3. Build and upload a reviewed release — PC PowerShell

Use a fresh release ID each time:

```powershell
$DemoRelease = 'planner-demo-20261202-review'
.\deploy\Build-DemoRelease.ps1 -ReleaseId $DemoRelease
scp -o IdentitiesOnly=yes -i $SshKey ".\deploy\artifacts\$DemoRelease.tar.gz" "${DemoHost}:~/"
ssh -o IdentitiesOnly=yes -i $SshKey $DemoHost
```

`Build-DemoRelease` builds the SQL model and publishes the website, API and dedicated demo
administrator and persisted SQL acceptance harness. It removes development configuration, writes minimal defaults and includes the
DACPAC, explicit demo templates, this guide and a file/hash manifest. It includes **no personal
database export**. The script prints the archive SHA-256; keep it for the next step. `scp`
uploads the archive. The last command opens an interactive Ubuntu shell.

## 4. Check and extract — Ubuntu SSH shell

Set this variable again: PowerShell variables do not transfer into SSH.

```bash
set -euo pipefail
DEMO_RELEASE=planner-demo-20261202-review
sha256sum "$HOME/$DEMO_RELEASE.tar.gz"
tar -tzf "$HOME/$DEMO_RELEASE.tar.gz" | sed -n '1,20p'
```

The first command stops this shell on unexpected errors instead of continuing installation
after a failed step. Reconnect over SSH to investigate if it exits. Compare the hash to the
PC build output. The listing should start with the selected release
directory and contain only program/schema/ops files. Do not extract if the hash differs.

```bash
sudo install -d -m 0755 /opt/planner-demo/releases
sudo tar -xzf "$HOME/$DEMO_RELEASE.tar.gz" --no-same-owner --no-same-permissions -C /opt/planner-demo/releases
sudo chown -R root:root "/opt/planner-demo/releases/$DEMO_RELEASE"
sudo chmod -R a+rX "/opt/planner-demo/releases/$DEMO_RELEASE"
```

`install -d` creates the demo release directory. `tar` extracts the checked archive there;
the two flags avoid importing archive ownership or special permissions. `chown` makes the
programs administrator-owned. `chmod` lets service users read programs and traverse directories;
they do not get write access. These paths are separate from `/opt/planner`.

## 5. Prepare separate configuration — Ubuntu

First confirm .NET 10 is present, supported by this Ubuntu version and updated to the current
security patch. Both .NET and ASP.NET Core need at least **10.0.13**, which fixes the recorded
runtime cryptography advisory. The release is framework-dependent: the 9.0.21 NuGet pin does
not replace an older assembly provided by the installed shared framework. The configuration
helper and both systemd services reject affected runtimes before starting the demo.
Install/upgrade prerequisites only after
reviewing their effect on the already-running personal app.

```bash
dotnet --list-runtimes
sudo apt-get update
sudo apt-get install --yes unzip curl libunwind8
curl --fail --location https://go.microsoft.com/fwlink/?linkid=2389220 --output "$HOME/sqlpackage-170.6.60-linux.zip"
sudo install -d -m 0755 /opt/planner-demo-tools
sudo unzip -n "$HOME/sqlpackage-170.6.60-linux.zip" -d /opt/planner-demo-tools
sudo chmod 0755 /opt/planner-demo-tools/sqlpackage
/opt/planner-demo-tools/sqlpackage /Version
```

The first command lists installed runtimes. The remaining commands install the official
standalone Linux schema-publishing tool in a demo-only directory. They do not require a .NET
SDK and do not alter a database. Confirm the displayed version is 170.6.60 before continuing.
The download link is the Linux ZIP on Microsoft's download page reviewed on 3 December 2026.

```bash
sudo python3 "/opt/planner-demo/releases/$DEMO_RELEASE/ops/demo_server.py" configure --use-existing-sql-admin
```

This explicitly reads the existing root-only SQL administrator credential from
`/etc/planner/administrator.json` without displaying it. It does not reuse private runtime
logins or change their passwords. On a differently configured server, omit that flag to enter
the administrator login/password interactively. It
creates demo-only OS users/groups, random distinct runtime passwords, shared cookie-key storage,
an API TLS certificate and a key-protection certificate. Root-only administrator configuration
is stored separately from per-service configuration. It installs only the demo's public CA
certificate into Ubuntu's trust store, so the website can validate the local API certificate.
It does not change SQL Server's certificate, create a database, start services or publish a route.

The command refuses existing demo paths/users/groups instead of overwriting partial preparation.
If it fails, retain the files and inspect the cause rather than deleting/retrying blindly.
Add `--source-url https://github.com/YOUR_ACCOUNT/YOUR_REPOSITORY` only when that is the reviewed
repository address. Otherwise the in-app source link stays hidden.

## 6. Create the new demo database — Ubuntu

Run persisted SQL acceptance first. It creates a fresh timestamped `*_DemoTest` database,
publishes the schema, creates empty Identity tables, and tests isolation, concurrency,
expiry, restart rollback and cleanup. Test fixtures are retained; it never points these
failure-injection checks at `Planner_Demo` or the private planner. It does not provision the
two fixed runtime login names, so acceptance cannot take over those logins.

```bash
sudo python3 "/opt/planner-demo/releases/$DEMO_RELEASE/ops/demo_server.py" sql-test --release "/opt/planner-demo/releases/$DEMO_RELEASE"
```

Stop on failure and inspect the error. Only after SQL acceptance passes:

```bash
sudo python3 "/opt/planner-demo/releases/$DEMO_RELEASE/ops/demo_server.py" database --release "/opt/planner-demo/releases/$DEMO_RELEASE"
```

The helper verifies SQL version/TLS, refuses an existing database, creates `Planner_Demo`,
publishes the schema with possible-data-loss protection, creates empty Identity tables and
provisions `PlannerDemoWeb`/`PlannerDemoApi`. Existing SQL login names are refused rather than
adopted. It checks all 32 owner-scoped tables and their enabled filter/write policies, and
runs a synthetic create/read/end/cleanup check using the restricted runtime identities.
Normal accounts are forbidden in this database. SQL credentials are passed through protected
environment/profile files, not command-line passwords.

The helper retains a partial database after failure and never restores a backup over it. A
failure needs investigation. It does not mean the personal database was upgraded.

## 7. Install the two demo services — Ubuntu

For a first installation, `/opt/planner-demo/current` must not already exist. Stop here and
use the update procedure below if it does.

```bash
sudo ln -s "/opt/planner-demo/releases/$DEMO_RELEASE" /opt/planner-demo/current
sudo install -m 0644 "/opt/planner-demo/current/ops/planner-demo-api.service" /etc/systemd/system/planner-demo-api.service
sudo install -m 0644 "/opt/planner-demo/current/ops/planner-demo-web.service" /etc/systemd/system/planner-demo-web.service
sudo systemctl daemon-reload
sudo systemctl enable --now planner-demo-api planner-demo-web
```

`ln -s` selects the first release. `install` copies only the two new demo unit files.
`daemon-reload` asks systemd to read them. `enable --now` starts them and enables boot startup.
The unit files use separate users, protect the filesystem and allow writes only to the shared
demo key directory. They do not replace or restart `planner-web`/`planner-api`.

```bash
sudo systemctl status planner-demo-api planner-demo-web --no-pager
curl -I -H 'Host: kylesplanner.co.uk' -H 'X-Forwarded-Proto: https' http://127.0.0.1:5081/Demo
curl -I https://localhost:7188/api/account/me
sudo journalctl -u planner-demo-api -u planner-demo-web --since '10 minutes ago' --no-pager
```

`status` checks service health. The first `curl` checks the website locally with the same host
and trusted proxy scheme Caddy will supply; expect a successful demo page. The API check must
validate TLS without `-k`; an unauthenticated 401/405 can be expected, depending on the route's
HTTP methods. `journalctl` shows startup errors. Resolve TLS, permission, cleanup or repeated
worker errors before public routing. API and SQL listeners must remain non-public.

### Configuration file errors and repeated restarts

If both demo services restart with `api.private.json`/`web.private.json` reported missing,
stop only those services and inspect the file/directory metadata (not credential contents).
The first prepared helper used `mkdir(mode=...)` under umask 0077 without restoring the intended
directory permissions. That made the parent directories root-only, so the service accounts
could not see their existing files. Current source applies the intended directory modes explicitly.

For an existing installation affected by that helper, repair only these directory modes:

```bash
sudo systemctl stop planner-demo-web planner-demo-api
sudo stat -c '%a %U:%G %n' /etc/planner-demo /var/lib/planner-demo /etc/planner-demo/api.private.json /etc/planner-demo/web.private.json
sudo chmod 0755 /etc/planner-demo /var/lib/planner-demo
sudo chmod 0750 /etc/planner-demo/api-tls /etc/planner-demo/login-keys
sudo -u planner-demo-api python3 -c 'import json; json.load(open("/etc/planner-demo/api.private.json")); print("API configuration readable")'
sudo -u planner-demo-web python3 -c 'import json; json.load(open("/etc/planner-demo/web.private.json")); print("Website configuration readable")'
```

After both readability checks succeed, start the two demo services and inspect current logs.
Keep individual configuration/private key files restricted to their existing root/service
owners. Recreating configuration, restoring a database or changing private planner services
is not part of this repair.

## 8. Add a password-protected preview - approval required

This stage needs ownership of the domain, reviewed public bindings and an approved firewall/DNS
change. Buy `kylesplanner.co.uk` only after checking availability and the actual renewal total.
Create an A record for the chosen name pointing to the VPS public IPv4; point `www` at the same
destination. Add IPv6 only after verifying the actual IPv6 listener and route.

Caddy's package starts a service automatically. If it is not already installed, use the
[official Ubuntu installation instructions](https://caddyserver.com/docs/install#debian-ubuntu-raspbian)
at this stage, after listener review. If Caddy already serves other applications, merge the new
site blocks into its existing configuration; do not replace that file wholesale.

```bash
caddy hash-password
sudoedit /etc/caddy/Caddyfile
```

The first command interactively hashes a separate review password. In the editor, merge
`/opt/planner-demo/current/ops/Caddyfile.example`, replace `PUBLIC_IPV4` with the reviewed address
actually assigned to the server, and replace `REVIEW_PASSWORD_HASH` with that hash. Keep its
`basic_auth` block for Kyle's review. The explicit HTTP block keeps Caddy's redirect listener
on the selected interface rather than relying on an automatically generated wildcard listener.

```bash
sudo caddy validate --config /etc/caddy/Caddyfile
sudo systemctl reload caddy
```

Validation checks the edited configuration without applying it. Reload applies the valid site.
If this is Caddy's first installation and it is not running, start it after validation instead.
Allow inbound TCP **80 and 443** through the host and OVH firewalls after approval, retaining
the existing SSH/Tailscale access rules. Do not run a firewall reset or blanket enable command
from this guide; firewall commands depend on the actual host's current rules. Keep 1433,
5081 and 7188 closed publicly. Caddy handles public TLS issuance/renewal for the selected domain.

Visit `https://kylesplanner.co.uk` on desktop and phone. Enter the review credentials, then use
Try demo. Test two independent visitors, separate tabs, edits/refresh, cancel/confirm restart,
end, idle/absolute expiry, an outage and cleanup after restarting only the demo API. Check
service memory/CPU with `systemctl show ... -p MemoryCurrent -p MemoryPeak` and `top`; tune
resource limits against measured headroom rather than assuming the VPS has 8 GB.

## 9. Open employer access — final approval required

For the shared login entry and demo subdomain, first follow [login integration](LOGIN-INTEGRATION.md).
It stages host/URL configuration separately and requires acceptance of the persistent application's
data-preserving upgrade before changing the main domain to normal sign-in.

After Kyle approves the protected preview, remove only the demo site's `basic_auth` block,
validate and reload Caddy again. Confirm a fresh private browser can reach Try demo without
credentials, the personal planner remains private, and no demo edit appears in another visitor's
planner. Update the README and GitHub About URL to the tested live address, then publish/pin
the reviewed repository. Neither GitHub push nor the CI workflow performs this release for you.

## Updates, rollback and routine operation

Build/upload/extract each new release under a fresh name. Compare `schema` in both releases'
`release.json`. This fingerprints schema/Identity source, not changing DACPAC ZIP timestamps.
If the schema hash differs, prepare and rehearse an explicit demo-only schema
upgrade first; changing the program symlink does not migrate or roll back SQL. Do not call the
fresh-database command on an existing demo. Keep the previous program release until acceptance.

For a reviewed **same-schema** program update, record the old path with `readlink -f
/opt/planner-demo/current`, then:

```bash
sudo systemctl stop planner-demo-web planner-demo-api
sudo ln -s "/opt/planner-demo/releases/$DEMO_RELEASE" /opt/planner-demo/current.next
sudo mv -T /opt/planner-demo/current.next /opt/planner-demo/current
sudo systemctl start planner-demo-api planner-demo-web
```

The stop prevents mixed program versions. A new symlink is prepared and atomically renamed
over the current symlink, then only demo services restart. If health checks fail, repeat these
steps with the recorded previous release path. Keep the same private configuration/keys and
do not restore any personal database. Schema rollback requires its own rehearsed plan.

To withdraw the demo quickly, remove its public proxy route and reload Caddy, then stop only
`planner-demo-web`/`planner-demo-api`. Leave the database and releases for investigation.

Review security/runtime updates, service logs, disk growth and cleanup regularly. Demo content
is disposable; anonymous revocation tombstones remain and need an eventual retention policy.
Personal backups continue under the existing independent policy. Store protected configuration
and recovery material safely, never in the public repository or website directory.

Check local certificate expiry before it becomes urgent:

```bash
sudo openssl x509 -in /etc/planner-demo/api-tls/server.crt -checkend 2592000 -noout
sudo openssl x509 -in /etc/planner-demo/login-keys/protection.crt -checkend 15552000 -noout
```

These return failure when less than 30 days/API or 180 days/protection remain. Renew the API
with `sudo python3 /opt/planner-demo/current/ops/demo_server.py renew-api`, then restart the
demo API and check TLS again. Key-protection rotation must retain old decryption certificates;
do not replace that certificate/key blindly.

Sources checked while preparing this guide: [SqlPackage 170.6.60](https://learn.microsoft.com/en-us/sql/tools/sqlpackage/release-notes-sqlpackage?view=sql-server-ver17),
[schema publish](https://learn.microsoft.com/en-us/sql/tools/sqlpackage/sqlpackage-publish?view=sql-server-ver17),
[Caddy binding/automatic redirects](https://caddyserver.com/docs/caddyfile/options#default_bind),
[Caddy review gate](https://caddyserver.com/docs/caddyfile/directives/basic_auth).
