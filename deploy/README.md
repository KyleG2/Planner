# Put Planner on your private server

This package is for **one dedicated Ubuntu 24.04 LTS x64 VPS**, preferably with 8 GB RAM. Your PC can be switched off after deployment. Your Android phone and PC connect through Tailscale, then sign in to Planner normally. There is no public registration or public database/API endpoint.

The scripts prepare the server; they do not buy a VPS or automatically change your Tailscale access policy. They target your **existing, upgraded, account-owned PlannerDb**. Do not run SetupLocalAccounts again or create a replacement account for the move. A database backup carries your account, password hash and records together. Old Windows login sessions do not migrate; sign in again on the server.

The Linux installation needs a first rehearsal on the actual VPS. Local builds and automated checks cannot prove the provider's firewall, Linux service permissions, TLS trust store, Tailscale configuration or backup-provider authentication. Complete the checks in step 9 before relying on it every day.

```text
Android / PC ── Tailscale + HTTPS ── VPS: Tailscale Serve
                                        │ loopback HTTP
                                        ▼
                                   Planner website
                                        │ verified local HTTPS
                                        ▼
                                    Planner API
                                        │ verified SQL TLS
                                        ▼
                                  SQL Server Express

Nightly: SQL backup → verify → encrypted recovery archive → your cloud storage
```

Only the same-machine hop from Tailscale Serve to the website uses HTTP. It binds to `127.0.0.1`, so that hop does not cross a network. Website/API database accounts are separate and restricted. Root-only administrator credentials handle setup, account management and backups. The website never receives the SQL administrator password.

## 1. Create the VPS and a way to recover access

Choose Ubuntu **24.04**, **x64/AMD64**, approximately **8 GB RAM** and at least **60 GB disk**. Avoid ARM, Windows Server and SQL Developer/Evaluation editions. Check the provider's total price including VAT, backups and renewal terms against your £10/month budget.

Enable MFA on your hosting and Tailscale accounts. Keep the provider's recovery-console access available. In the provider firewall initially allow SSH TCP 22 **only from your PC's current public IP**, deny other unsolicited inbound connections, and permit outgoing connections. Do not open 1433, 7443, 5080, 80 or 443 to the public Internet. Optional UDP 41641 helps Tailscale connect directly; it can also relay without this incoming port.

On your **PC, in PowerShell**, create an SSH key if you do not already have one:

```powershell
ssh-keygen -t ed25519
```

Choose a passphrase. Give the provider the **`.pub` public key**, never the private file. The provider tells you the server's address and username (often `ubuntu`). Connect:

```powershell
ssh ubuntu@YOUR_SERVER_PUBLIC_IP
```

Verify the first-connect fingerprint against the provider's console. Follow the provider's instructions if its initial user differs. All later `sudo` commands below run **inside this server terminal**, not PowerShell.

## 2. Build the release on your PC

Stop your development website/API before making the final database export, so records cannot change between export and row-count verification. Your LocalDB database itself can stay running.

In **PowerShell**, from the project folder:

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
.\deploy\Build-Release.ps1
.\deploy\Export-Database.ps1
```

These commands print the actual filenames and SHA256 checksums. `deploy/artifacts` now contains:

- `planner-YYYYMMDD-HHMMSS.tar.gz`: website, API, account tool, maintenance tool, deployment scripts and release manifest. No database or private production settings.
- `PlannerDb-....bak`: verified full backup containing your private data.
- `PlannerDb-....bak.inventory.json`: table row counts for checking the move.

Use **the real printed filenames** in later commands; angle-bracket placeholders are descriptions, not literal filenames. Keep the `.bak` private and keep your original LocalDB until the move has been checked.

Upload the release first:

```powershell
scp .\deploy\artifacts\planner-YYYYMMDD-HHMMSS.tar.gz ubuntu@YOUR_SERVER_PUBLIC_IP:~
```

On the **server**, verify its checksum matches the PC output, then unpack:

```bash
sha256sum ~/planner-YYYYMMDD-HHMMSS.tar.gz
tar -xzf ~/planner-YYYYMMDD-HHMMSS.tar.gz -C ~
sudo python3 ~/planner-YYYYMMDD-HHMMSS/ops/planner_server.py bootstrap
```

Bootstrap installs .NET 10, SQL Server **2025 Express**, Tailscale and backup utilities from vendor/Ubuntu repositories. Running bootstrap accepts Microsoft's SQL Server EULA and selects the free Express edition. It creates dedicated service users, local TLS certificates and random database passwords stored under `/etc/planner` with restricted permissions. It refuses to adopt a pre-existing unrelated SQL server. Initial SSH is preserved so you cannot accidentally lock yourself out during setup. Do not repeatedly run bootstrap for routine updates; it is for initial server preparation.

## 3. Make the network private

Install Tailscale on the PC and Android phone, and sign in to the same personal Tailscale account. On the **server**:

```bash
sudo tailscale up --hostname=planner-server
tailscale status
```

Follow the printed sign-in link on your PC. Approve the server in the Tailscale admin console if device approval is enabled. Record the server's full DNS name, such as `planner-server.example-tailnet.ts.net`.

In Tailscale's access controls, replace the default allow-all network rule with the following policy **using your three real Tailscale IPv4 addresses** from the Machines page. This example is for a new tailnet containing only these devices; preserve other deliberate rules if you already use Tailscale elsewhere. Existing broad grants/ACLs are additive, so leaving an allow-all rule would undo this restriction.

```json
{
  "hosts": {
    "my-pc": "100.64.0.10",
    "my-phone": "100.64.0.20",
    "planner-server": "100.64.0.30"
  },
  "grants": [
    { "src": ["my-pc", "my-phone"], "dst": ["planner-server"], "ip": ["tcp:443"] },
    { "src": ["my-pc"], "dst": ["planner-server"], "ip": ["tcp:22"] }
  ],
  "tests": [
    { "src": "my-phone", "accept": ["planner-server:443"], "deny": ["planner-server:22", "planner-server:1433", "planner-server:7443"] },
    { "src": "my-pc", "accept": ["planner-server:22", "planner-server:443"], "deny": ["planner-server:1433", "planner-server:7443"] }
  ]
}
```

Keep Funnel disabled and do not add a Funnel capability. Enable MagicDNS and HTTPS certificates in the Tailscale DNS settings. Device names used for certificates can appear in public certificate-transparency logs; the name is not the security boundary. Device membership, network rules and Planner sign-in protect access. Consider disabling **node key expiry for this server only**, so it keeps working unattended; retain MFA and device approval for your account.

In a **second PC terminal**, verify ordinary SSH works over Tailscale:

```powershell
ssh ubuntu@planner-server.example-tailnet.ts.net
```

Only after that succeeds, on the **server**:

```bash
sudo ufw allow in on tailscale0 to any port 22 proto tcp
sudo ufw delete allow 22/tcp
sudo ufw status verbose
```

Now remove the public SSH allowance at the provider firewall too. Keep the provider recovery console as the fallback. This uses normal OpenSSH over Tailscale; it does not enable Tailscale SSH or expose the API/database to the tailnet.

## 4. Set up encrypted backups before using real data

The server encrypts each recovery archive with an **age public key**. Keep the private recovery key somewhere independent of the VPS and backup storage. Losing that key makes the backups unreadable. Anyone holding both the key and an archive can read its contents, including account hashes and server secrets.

As your **ordinary server user**, generate it once:

```bash
umask 077
age-keygen -o ~/planner-recovery-key.txt
age-keygen -y ~/planner-recovery-key.txt > ~/planner-recipient.txt
```

On your **PC**, copy the private key into a private folder and a second safe location such as an encrypted USB/password-manager attachment:

```powershell
scp ubuntu@planner-server.example-tailnet.ts.net:~/planner-recovery-key.txt "$env:USERPROFILE\Documents\planner-recovery-key.txt"
```

After verifying the copies, remove the server's private-key staging file. The server needs only `planner-recipient.txt` to make encrypted backups. It does not need the private key for nightly operation.

Configure an off-server destination using your existing cloud storage (for example Google Drive/OneDrive), or an object-storage bucket. The archives are encrypted before upload. On the **server**:

```bash
sudo rclone config --config /etc/planner/rclone.conf
```

Create a remote named `personal`. Select the storage provider and follow its prompts. When it asks whether to use a web browser on the headless server, answer **no**, then follow the printed authorization instructions on your PC. This may require installing rclone on the PC; use its [official downloads](https://rclone.org/downloads/) and [headless setup guide](https://rclone.org/remote_setup/). Choose the narrowest scope/folder your provider supports; a dedicated backup account/bucket is ideal. Never paste its authorization token into source files or this chat.

On the **server**, finish configuration with your actual hostname:

```bash
sudo python3 ~/planner-YYYYMMDD-HHMMSS/ops/planner_server.py configure \
  --hostname planner-server.example-tailnet.ts.net \
  --recipient-file ~/planner-recipient.txt \
  --backup-remote personal:PlannerBackups
```

The tool saves host settings and separate runtime SQL credentials in protected JSON files. A nightly systemd timer is enabled after installation. The reviewed retaining workflow creates a new checksum-verified SQL backup and restricted restore, runs `DBCC CHECKDB` and schema security checks, and streams an encrypted archive containing the database, configuration, login keys and current program release to the configured off-server destination. It verifies the remote bytes against the local archive and retains the raw backup, restricted restore, encrypted archive and receipt. The source inventory comes from the restore. Monitor available disk space: every run retains additional database files, and backup fails rather than deleting old files when the reviewed capacity reserve cannot be maintained. The first scheduled upgraded-schema run must be checked after installation.

Remote archives are **not automatically deleted**. Set a suitable storage lifecycle/retention policy (for example 30–90 days), or periodically remove older copies after testing recovery. Check your quota. Provider snapshots are a useful extra, but do not replace these independent backups.

## 5. Transfer and restore your database

On the **PC**, now using the private server hostname:

```powershell
scp .\deploy\artifacts\PlannerDb-....bak ubuntu@planner-server.example-tailnet.ts.net:~
scp .\deploy\artifacts\PlannerDb-....bak.inventory.json ubuntu@planner-server.example-tailnet.ts.net:~
```

On the **server**, compare the backup's SHA256 with the PC output, then install:

```bash
chmod 600 ~/PlannerDb-....bak ~/PlannerDb-....bak.inventory.json
sha256sum ~/PlannerDb-....bak
sudo python3 ~/planner-YYYYMMDD-HHMMSS/ops/planner_server.py deploy \
  ~/planner-YYYYMMDD-HHMMSS \
  --database-backup ~/PlannerDb-....bak \
  --inventory ~/PlannerDb-....bak.inventory.json
```

The tool restores into a **new PlannerDb only** and never uses `WITH REPLACE`. It checks that account ownership/RLS are present, compares restored row counts with the export, maps separate runtime users, starts the services and verifies both hosts. All SQL data/log files move to Linux paths automatically. It never publishes a DACPAC over your data. If importing fails after restore, it leaves the restored database for inspection; do not drop it or repeatedly attempt import without checking the error. After fixing a setup problem, an interrupted first import can be retried with the same command plus `--resume-import`: it reuses the existing database only after the same ownership and row-count checks. If installation already wrote its deployment state, retry as an update without the initial-import arguments instead.

After a successful move and recovery test, remove the uploaded unencrypted `.bak` from your server home directory. Keep your original PC database and an independent backup until you are satisfied with the move.

## 6. Enable private HTTPS

On the **server**:

```bash
sudo tailscale serve --bg --https=443 http://127.0.0.1:5080
tailscale serve status
tailscale funnel status
```

Follow any Tailscale HTTPS enablement link. `serve status` must show your private HTTPS site. `funnel status` must not show a publicly shared site. Do not run `tailscale funnel`. The `--bg` setting survives a server restart.

Visit `https://planner-server.example-tailnet.ts.net` on your PC with Tailscale connected. Sign in using your existing Planner username/password. There should be no browser certificate warning. The internal CA is trusted only on the VPS; you do not install it on your phone or bypass certificate warnings.

## 7. Use it on Android

Connect Tailscale, open Chrome and visit the same HTTPS address. Sign in, then use Chrome's menu → **Add to Home screen / Install app** (wording depends on Chrome). The manifest provides the name, icon and app-style window. This is an online app; installation does not provide offline logging.

The navigation collapses into a menu. Form controls and menus have touch targets, routine/workout titles can be edited with a tap in edit mode, and dialogs fit the available height. Habits default to **Day view** on a small screen, with the monthly angled-header grid still available. The view preference lasts for the browser session and clears when accounts change. Time and number entries use the phone keyboard/picker; future and frozen dates remain locked in both views.

Keep Tailscale connected while using Planner. Wait for a saved confirmation before closing a workout or changing pages. An offline banner explains that changes still need a connection; it does not claim that unsent changes are safely stored. Workout draft recovery is available where already implemented, but there is no general offline queue for habits, routines or schedules. No service worker caches private pages/API responses.

## 8. Updates and account administration

On the PC, run `Build-Release.ps1` again; upload/extract the new release as before. On the server:

```bash
sudo python3 ~/planner-NEW/ops/planner_server.py deploy ~/planner-NEW
```

An update verifies every packaged file, checks the schema fingerprint, stops the app to prevent concurrent writes, takes a verified off-server backup, switches the release, starts the services and checks health. Persistent configuration/login keys remain outside the release. If an application-only update fails its health checks, the previous program release is restarted. A schema change refuses to proceed unless you explicitly supply a reviewed migration:

```bash
sudo python3 ~/planner-NEW/ops/planner_server.py deploy ~/planner-NEW \
  --migration /absolute/path/to/reviewed-migration.sql
```

For the 11 October 2026 Day Plan update, use `~/planner-NEW/ops/Migrations/20261011-DayPlan.sql`. This cumulative migration also includes the earlier UI/rest update. See [the release notes](../docs/Day-plan-2026-10-11.md) for the exact command, local upgrade and review checklist. Apply this migration with the matching release, including its updated maintenance utility.

The migration runs in a transaction; `GO` batch separators are supported. It must update the restored PlannerDb in place and must not contain SQLCMD directives, its own transaction management, `USE`, backup/restore operations or other non-transactional operations. Test it on a disposable restored copy first. There is **no automatic database downgrade**. After a migration failure or a migrated release failing health checks, the services stay stopped so recovery can be assessed against the pre-update backup.

An interrupted migration creates `/var/lib/planner/pending-migration.json` and blocks ordinary retries. If it records `"status": "applied"`, fix the application/startup problem and resume the **same** release with `--resume-migrated`, omitting `--migration`. The SQL will not be run again. A `"started"` marker means the outcome needs inspection; establish whether its transaction committed before an administrator clears the marker or restores a backup. Do not simply delete this marker to bypass a failed deployment.

To manage users locally on the server (passwords are prompted privately):

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account create another-user
sudo python3 /opt/planner/current/ops/planner_server.py account reset-password another-user
sudo python3 /opt/planner/current/ops/planner_server.py account disable another-user
```

Do not use `--claim-existing` on an already migrated deployment. Existing data belongs to your original account; new accounts start empty.

Ubuntu security updates are enabled without automatic reboots. Once a month, first take a backup, then apply available operating-system/.NET/SQL/Tailscale updates and reboot during a time you are not logging anything:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py backup
sudo apt-get update
sudo apt-get upgrade
sudo reboot
```

After reconnecting, run `check` and sign in. Periodically remove unused old program releases after confirming the current one and its backup; releases are retained to allow investigation/rollback. Monitor available disk with `df -h`.

## 9. Acceptance checks before relying on Planner

On the server:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py check
sudo python3 /opt/planner/current/ops/planner_server.py backup
sudo ss -lntp
sudo find /var/lib/planner/keys -maxdepth 1 -name '*.xml' -printf '%m %g %f\n'
sudo journalctl -u planner-web -u planner-api -u planner-backup -u planner-certificates --since today --no-pager
```

Confirm 1433, 7443 and 5080 listen only on loopback. `check` tests liveness/database ownership and the age of the last off-server backup; it is not a full authenticated functional test. The journal should not contain repeated permission, certificate or database errors. Do not post logs containing personal data or secrets publicly.

After signing in, the key-file listing should show `640 planner-keys` for each XML file. Both service accounts need to read the same certificate-encrypted keys. The repository publishes files atomically inside the shared group directory; it does not use the framework's owner-only temporary-file permissions. A restart followed by sign-in and a save checks that the website and API can still share them on Linux.

On Android, turn Wi-Fi off and test through mobile data with Tailscale on: sign in, open your routines, log a small workout, enter a habit, tick a to-do, open the schedule and refresh to confirm persistence. With Tailscale off, the site must be unreachable. Restore Tailscale afterwards. Verify another device without your network permission cannot connect. Check at least one other disposable Planner account sees no records belonging to you if you plan to invite others.

Reboot the VPS and repeat sign-in plus one save. Stop your PC and verify the phone still works. Confirm a nightly backup reaches your off-server storage. Finally, decrypt one downloaded archive and rehearse recovery before deleting any original data.

## Recovery and troubleshooting

If the phone cannot connect: check Tailscale is on, the device is approved, the IP-based policy still matches it, the VPS is running and the server node key has not expired. If the website loads but requests fail: inspect API logs, SQL service status and the TLS certificate checks. Never solve TLS errors by setting `TrustServerCertificate=True` or disabling HTTPS validation.

Internal API/SQL certificates renew automatically when within 30 days of expiry, reusing the private CA and restarting the services. CA and login-key wrapping certificates have a longer life and are checked for approaching expiry. For planned login wrapping-key rotation, give both hosts the new `CertificatePath`/`CertificateKeyPath` and retain old certificate/private-key pairs in `PlannerIdentity:PreviousCertificates` in **both** private JSON files. Keep the same persistent key-ring directory and application name. Do not regenerate/delete old keys during ordinary updates.

Backups are `age`-encrypted tar archives. On a trusted recovery machine with age installed, download an archive and decrypt it with your saved private key:

```bash
umask 077
age --decrypt --identity /safe/path/planner-recovery-key.txt \
  --output recovery.tar.gz planner-TIMESTAMP.tar.age
mkdir recovery
tar -xzf recovery.tar.gz -C recovery
```

The archive contains `database/PlannerDb.bak`, `database/inventory.json`, `release/`, `etc/planner/` and `var/lib/planner/`. Treat the extracted contents as secrets.

For disaster recovery on a **new empty VPS**, repeat bootstrap, Tailscale setup and configure. Deploy `recovery/release` using its recovered database backup and inventory. This creates fresh server SQL credentials/TLS keys while retaining every account and database record; sign in again. Do **not** overwrite the new administrator JSON with the old file, because the new SQL server has a different `sa` password. The archived login keys/configuration are retained for an administrator who needs to preserve existing protected sessions; copying those requires preserving the shared directory permissions and corresponding certificate/private-key pairs. For this app, simply signing in again is the normal recovery path.

To roll back a failed database migration, restore its pre-update archive to a **new isolated database/server first**, inspect it and test the corresponding archived release. The restore helper intentionally refuses to overwrite a database. Do not drop a live database as a shortcut to get past that protection.

## Verification commands for developers

```powershell
dotnet run --project .\Tests\ProductionHosting\ProductionHosting.csproj
python -m unittest discover -s .\deploy\tests
dotnet run --project .\Tests\IdentityIsolation\IdentityIsolation.csproj -- http://localhost:5038 http://localhost:5288
```

The final command requires the two test hosts and the isolated `PlannerAccountsTests` LocalDB fixture described in the account guide. It must never point to a production database. Production-hosting checks cover certificate-encrypted shared keys, restart/rotation and forwarded-header spoofing; deployment tests cover archive tampering, unsafe paths and schema-change gating.

Official references: [ASP.NET key protection](https://learn.microsoft.com/en-us/aspnet/core/security/data-protection/configuration/overview?view=aspnetcore-10.0), [trusted proxies](https://learn.microsoft.com/en-us/aspnet/core/host-and-deploy/proxy-load-balancer?view=aspnetcore-10.0), [SQL Server on Ubuntu](https://learn.microsoft.com/en-us/sql/linux/quickstart-install-connect-ubuntu?view=sql-server-ver17), [SQL TLS](https://learn.microsoft.com/en-us/sql/linux/security/encrypted-connections?view=sql-server-ver17), [.NET on Ubuntu](https://learn.microsoft.com/en-us/dotnet/core/install/linux-ubuntu-install), [Tailscale Serve](https://tailscale.com/docs/features/tailscale-serve), [Tailscale access grants](https://tailscale.com/docs/reference/syntax/grants).
