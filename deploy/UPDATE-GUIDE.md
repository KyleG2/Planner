# Planner app update guide

Personal deployment handbook for Kyle

Prepared 29 September 2026

Use this guide whenever a tested feature or fix is ready to move from your Windows PC to your existing Ubuntu server. A normal update packages the program, uploads it through Tailscale, backs up the live database and replaces the running application. Your account and existing records stay on the server.

**The server database is your live copy. Do not replace it with your development database when updating.** Keep development and everyday use separate after the initial migration.

## Your deployment details

| Setting | Value |
|---|---|
| Website | https://planner-server.tailc36030.ts.net |
| Private server address | 100.121.225.22 |
| SSH user | ubuntu |
| Windows project folder | C:\CODING PROJECTS\MVC web app\Planner |
| Windows SSH key | C:\Users\kyleg\.ssh\planner_vps |
| Server platform | Ubuntu 24.04 x64 with .NET 10 and SQL Server 2025 Express |
| Database | PlannerDb |
| Encrypted cloud backups | OneDrive folder PlannerBackups |

## Route through this guide

Sections 1 to 5 cover a normal update. Read sections 6 and 7 when database definitions change. Sections 8 to 11 cover troubleshooting, backup recovery, returning to an earlier release and server maintenance. Section 12 is a reusable deployment record.

**Quick checklist:** test the feature; classify the database change; build a unique release; upload and verify it; check server health; deploy; check health again; test on Android; record the release and backup.

## Scheduling release and public maintenance page

Both public Caddy sites import `/etc/caddy/planner-maintenance.caddy` inside their site blocks. The packaged source is `ops/maintenance.caddy`. Keep a copy of the previous proxy configuration, validate the candidate with `caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile`, then reload Caddy. Keep Caddy running through application restarts.

On a proxy connection failure, HTML GET and HEAD requests receive a non-cacheable 503 page that retries after 20 seconds. Other requests receive a plain 503. This cannot cover a stopped proxy, disconnected server or direct Tailscale connection that bypasses Caddy. During maintenance, check the public URL with an explicit `Accept: text/html` header. Afterward verify the login and demo pages, a fresh demo session and versioned CSS and JavaScript responses.

The December scheduling upgrade uses the complete generated `ops/plan-management.sql` in both releases. The dated migration under Migrations only adds a column. Rehearse the complete batch on a restored database and compare the inventory. Use the personal installer's retained backup workflow for the reviewed source release. For the isolated demo, back up and verify its database, then use the staged demo administrator's `migrate-plans` and `runtime-check` commands with the protected demo credentials. Preserve the previous application releases. If migration succeeds but startup fails, inspect the recorded migration state and use the existing resume procedure.

Production push settings live in a systemd drop-in for planner-api. Preserve the restricted push directory under /var/lib/planner and the Data Protection key ring together. Both are included in retained server backups. A SQL-only restore cannot recover subscriptions. The temporary demo keeps push disabled.

## First time using this handbook

Before treating updates as routine, confirm that the private website opens on both devices, the Tailscale policy limits access to the intended PC and phone, and your recovery key has two safe copies. Complete a restart test and an encrypted-backup recovery rehearsal. A passing server check alone does not prove those browser and recovery steps.

<!-- page -->

# 1 Prepare for an update

## Know which terminal you are using

**PC PowerShell** means a terminal on Windows, usually showing a prompt beginning PS C:\. Run build, upload and download commands there. **Server Ubuntu** means a terminal after SSH sign-in, usually showing ubuntu@vps-fca57759. Run sudo, deployment and service commands there. Type exit to leave SSH and return to PowerShell.

Copy only the commands, without the prompt. PowerShell variables such as $releaseId do not carry into the Ubuntu session. Linux commands and filenames are case sensitive. A backslash at the end of a Linux line continues the command; PowerShell uses different syntax.

## Get a clear handover for each feature

Before building, have the developer identify the exact source version, relevant tests, whether any database objects or Identity definitions changed, and any production configuration changes. A new table, column, stored procedure, index, security rule or user field normally needs the database-update route. Even a SQL comment can change the release fingerprint.

If a migration is needed, request a reviewed SQL file for the exact currently installed version, its test results against an isolated database, its checksum and any data-loss or compatibility implications. Ask for any required changes to ownership checks, row-level security, runtime permissions and the maintenance tool to be included in the same release.

Suggested request: Prepare this feature for my existing Planner VPS. State whether it needs a database migration or production configuration changes. Provide the migration if required, test it without changing production, and give me the release and recovery instructions.

## Keep the live data safe

Ordinary updates do not use Export-Database.ps1, --database-backup, --inventory, bootstrap, SetupLocalAccounts or --claim-existing. Do not publish a DACPAC to the live database as a shortcut. Those are not part of the update procedure.

The installer does not generate migration SQL or infer it from the project. The database fingerprint is a change detector, not a comparison of every live database object. Stored procedure edits also require a migration. A data-only migration whose source fingerprint is unchanged is not supported by the normal --migration path; request a reviewed release plan instead of altering the manifest to bypass the check.

## Choose a quiet time

Save any workout or other entry and stop editing on all devices. Keep the PC awake, connected to power and connected to Tailscale. Build and upload while the app is still available. The actual deployment stops the website and API while it backs up and switches versions; allow several minutes, potentially longer for backups or migrations.

Keep your original source changes saved in version control where possible. The build packages the files currently on disk, including uncommitted changes; it does not automatically select or merge a Git branch.

<!-- page -->

# 2 Build and upload on Windows

## Test before packaging

Use your development database to test the feature. Run the relevant project checks separately and stop if any fail. These two existing checks cover production hosting and deployment safety; they are not a substitute for feature tests. The Python command assumes Python is installed on your PC.

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
dotnet run --project .\Tests\ProductionHosting\ProductionHosting.csproj
python -m unittest discover -s .\deploy\tests
```

Additional checks exist under Tests for WorkoutRules, ScheduleRules and EntryRules. IdentityIsolation needs its specifically configured isolated test hosts and database; do not point it at your live website.

## Build one uniquely named release

Run this block in PC PowerShell. Keep the same window open for the upload. No source changes should be made during the build.

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
$releaseId = 'planner-' + (Get-Date -Format 'yyyyMMdd-HHmmss')
.\deploy\Build-Release.ps1 -ReleaseId $releaseId
```

Continue only if the build succeeds and prints Release and SHA256. If it fails, fix the error and build again with a new release ID. Do not upload the incomplete output. Record the release ID and checksum.

The package contains the website, API, account tool, maintenance tool, deployment script and service definitions. It removes development appsettings files and includes a file manifest. It does not contain your database. Custom secrets placed elsewhere in the project are not automatically scrubbed: review what the feature adds before packaging.

## Upload the archive

Run these in the same PC PowerShell window:

```powershell
$archive = Join-Path $PWD "deploy\artifacts\$releaseId.tar.gz"
$sshKey = Join-Path $env:USERPROFILE '.ssh\planner_vps'
Get-FileHash -Algorithm SHA256 -LiteralPath $archive
scp -o IdentitiesOnly=yes -i $sshKey $archive ubuntu@100.121.225.22:~/
```

Enter the SSH key passphrase when prompted. Continue only after scp completes successfully. Tailscale must be connected on your PC. If you reopened PowerShell, set $releaseId to the actual previously built name; do not generate a new timestamp for an existing archive.

**Do not edit an extracted release after building it.** The installer rejects missing, extra or modified files. If you need a correction, rebuild under a new release ID.

<!-- page -->

# 3 Check the server and unpack the release

## Connect from PC PowerShell

```powershell
$sshKey = Join-Path $env:USERPROFILE '.ssh\planner_vps'
ssh -o IdentitiesOnly=yes -i $sshKey ubuntu@100.121.225.22
```

Enter the key passphrase. After login you are in Ubuntu. An SSH key passphrase unlocks your PC key; a sudo prompt asks for the Ubuntu account password. Your Planner login is separate from both.

If SSH reports a changed host key, verify it through the OVH console before proceeding. The fingerprint recorded during setup was:

```text
SHA256:kocp1yWvE/2tJzf/IFd2XTRd7lvZgpHq2CEcVy1FPRY
```

## Check the existing installation

Run each command in Ubuntu. Save the current release name and last backup filename in your deployment record.

```bash
sudo python3 /opt/planner/current/ops/planner_server.py check
readlink -f /opt/planner/current
sudo cat /var/lib/planner/deployment.json
sudo cat /var/lib/planner/last-backup.json
df -h / /var/opt/mssql /var/backups/planner
```

The JSON files above contain release and backup metadata. Do not substitute /etc/planner/administrator.json, web.json, api.json or rclone.conf: those contain secrets.

If check fails, resolve the problem before an update. If the only problem is an old backup, run the backup command in section 9, then check again. Ensure the disk has room for another release, a database backup, a temporary restored database and encrypted archive copies. There is no single safe free-space threshold for every database size.

## Verify and extract the upload

Set release to the exact name printed by the PC build. Replace REPLACE_WITH_RELEASE_ID; do not leave that text in the command.

```bash
release='REPLACE_WITH_RELEASE_ID'
sha256sum "$HOME/$release.tar.gz"
```

Compare the complete checksum with the Windows value, ignoring letter case. If it differs, stop and upload again. If it matches:

```bash
tar -xzf "$HOME/$release.tar.gz" -C "$HOME"
ls "$HOME/$release/ops/planner_server.py"
```

The final command should print the script path. The release variable exists only in this SSH session. If you reconnect, set it again to the same release ID.

<!-- page -->

# 4 Install an ordinary app update

Use this section only when the release has no database-definition changes and no migration is required. For a database change, use sections 6 and 7 in place of the deployment command below.

## Start the update in Ubuntu

Confirm all devices have finished saving. Then run the deployment script from the NEW extracted release, not the older installed copy:

```bash
sudo python3 "$HOME/$release/ops/planner_server.py" deploy \
  "$HOME/$release"
```

Do not add the database-import arguments used for the initial installation. The server keeps its existing PlannerDb.

## What happens during deployment

The installer verifies the package, stages it under /opt/planner/releases and checks its database fingerprint. If a changed fingerprint needs a migration, it refuses before stopping the app.

For an accepted update it stops the website and API, takes a verified encrypted backup of the current installation to OneDrive, then switches the program release and starts both services. It checks service health, database ownership and runtime permissions. Production settings and login keys stay outside the release directory.

After recording the installed version, it takes another verified backup and enables the backup and certificate timers. The first backup is the recovery point for the old release; the second contains the new release. Record both filenames when printed.

**Wait for the final Installed message.** Avoid Ctrl+C or closing the SSH window while it runs. Output can pause during health checks, database verification, upload or download. If the connection drops, inspect the server as described in section 8 before starting another deployment.

## Verify completion

Successful completion prints Installed followed by your release ID. Run:

```bash
readlink -f /opt/planner/current
sudo python3 /opt/planner/current/ops/planner_server.py check
tailscale serve status
sudo cat /var/lib/planner/last-backup.json
```

The current path should end with the new release ID. Check should report healthy applications and a recent backup, with active services and timers. Serve should still show your private HTTPS website. Existing HTTPS configuration normally survives an app update; it does not need to be recreated each time.

If the command fails after switching releases, do not assume the old version is running. Follow section 8 and inspect the recorded release, services and backup status. A failure in the final backup can occur after the new version is already running.

<!-- page -->

# 5 Test the update before returning to daily use

## Check the website and phone

Open https://planner-server.tailc36030.ts.net with Tailscale connected. Confirm that the expected feature is present and that existing data remains visible. Sign out and back in once when authentication or permissions have changed.

On Android, test with Wi-Fi off and mobile data on. Save one small test entry, wait for its saved confirmation, navigate away and reopen it. Check the feature that changed and one unrelated feature. For a broad release, check routines, a workout, habits, to-dos and the schedule. Remove or clearly label test records afterward using the app's normal controls.

Check narrow-screen layout, touch menus, keyboard entry, scrolling and modal buttons. A passing health endpoint only confirms that the host responds; it does not test these interactions or every database procedure.

If the old screen seems cached, refresh or close and reopen the browser tab or installed app. Confirm the server's current release before clearing browser data. This app requires an internet connection; it does not provide general offline saving.

## Confirm access remains private

The intended policy permits the PC and phone to reach the server website on TCP 443, and only the PC to administer it on TCP 22. SQL 1433 and API 7443 are not exposed to those devices or the public Internet. Preserve the existing restrictive policy; adding broad allow rules would weaken it.

For the first completed deployment, and after networking changes, disconnect Tailscale on the phone and try a fresh private-browser request. It should fail to reach the site. Reconnect afterward. An already displayed page is not evidence of continued network access.

Check the website once with your PC switched off. This proves it is served by the VPS. Do not turn the PC off while it is still deploying.

## Record the result

Use section 12 to record the new release, source version, database migration if any, prior release, backup filenames, tests and outcome. Keep the last known working release and its pre-update backup until the new version has been used successfully.

A server reboot is not normally needed for an app-only update. Reboot testing is appropriate after the initial setup and after operating-system, runtime or service changes. See section 11.

## When the private website has not yet been enabled

This is a setup repair, not a normal update step. In Ubuntu:

```bash
sudo tailscale serve --bg --https=443 http://127.0.0.1:5080
tailscale serve status
tailscale funnel status
```

Follow the HTTPS enablement link if prompted. Keep MagicDNS enabled and Funnel disabled. Serve with --bg resumes after restarts; public access requires separate Funnel configuration. HTTPS hostnames appear in certificate-transparency records, while access remains governed by Tailscale. See the official Serve reference in section 12.

<!-- page -->

# 6 Prepare a database change

## What a migration means

A migration is a SQL file that changes the existing live database in place while preserving its records. For example, adding a habit field may require a new column and revised stored procedures. The app package alone cannot make those changes.

Build-Release.ps1 fingerprints SQL files under PlannerDb Tables, Stored Procedures, Functions, Indexes, Security and Types, plus the selected Identity context and user definitions. When this fingerprint differs from the installed version, deploy requires a reviewed migration. The fingerprint can change even when a SQL edit has no operational effect; have the developer classify the change rather than disabling the check.

## Required developer preparation

The migration must target the currently installed release. A script for last month's schema is not automatically safe for the version now running. Before deployment, ask for all of the following:

- A uniquely named SQL file and SHA256 checksum, with a plain-language description of what changes.
- A test on an isolated restored copy representative of production, including existing records and ownership rules. Never use production for the first migration test.
- A test of the new app against the migrated database, including relevant stored procedures and user isolation.
- A clear statement of destructive operations, transformed data, expected downtime and whether the previous app remains compatible.
- Updated deployment checks and permissions where the schema expands. The current maintenance tool contains explicit expected ownership counts; new protected tables may require changes to those checks.

Preserve user ownership on all new data. A migration must not make other accounts' records visible, create replacement owners or reset existing account passwords.

## Requirements of the current migration runner

The runner executes the file in one SQL transaction, splits ordinary GO batch separators and runs its ownership checks before committing. Each batch currently has a five-minute command timeout. The migration must be reviewed to fit this runner.

Do not include SQLCMD variables or directives, USE, explicit BEGIN TRANSACTION or COMMIT statements, database backup or restore operations, or other operations that cannot safely run within that transaction. Use CREATE OR ALTER where appropriate for stored procedures. The runner is not a general SQL safety validator: these requirements need review, not trust in automatic rejection.

The source fingerprint must match the release being deployed. Keep the migration outside the extracted release folder so it does not invalidate the package manifest. Use a filename linked to the release and record its checksum separately.

**If no suitable migration has been supplied, stop.** Do not restore your development database, use an old initial-upgrade script, edit release.json, or pass an unrelated SQL file to get through the check.

<!-- page -->

# 7 Deploy a database change

Complete the build, upload and server checks in sections 2 and 3 first. Keep the same release ID. The following example assumes the developer saved the reviewed migration as deploy\migrations\YOUR_MIGRATION.sql. Replace that filename with the real one.

## Upload the reviewed SQL from PC PowerShell

```powershell
Set-Location 'C:\CODING PROJECTS\MVC web app\Planner'
$migration = '.\deploy\migrations\YOUR_MIGRATION.sql'
$sshKey = Join-Path $env:USERPROFILE '.ssh\planner_vps'
Get-FileHash -Algorithm SHA256 -LiteralPath $migration
scp -o IdentitiesOnly=yes -i $sshKey $migration ubuntu@100.121.225.22:~/
```

In Ubuntu, set the actual filename and verify the checksum matches:

```bash
migration='YOUR_MIGRATION.sql'
chmod 600 "$HOME/$migration"
sha256sum "$HOME/$migration"
```

If it differs, stop. Keep all devices out of the app once the update starts.

## Apply the release and migration together

In Ubuntu, with release set to the new extracted release name:

```bash
sudo python3 "$HOME/$release/ops/planner_server.py" deploy \
  "$HOME/$release" --migration "$HOME/$migration"
```

The installer takes its pre-update backup before applying SQL. After migration it provisions permissions, starts and checks the new app, records the new release and creates the final backup. When it finishes successfully, run the section 4 checks and section 5 phone tests.

## If migration fails

The installer deliberately keeps services stopped when a migration or subsequent startup fails. An interrupted migration is recorded in /var/lib/planner/pending-migration.json. Inspect it with:

```bash
sudo cat /var/lib/planner/pending-migration.json
```

If status is started, the outcome must be investigated. A normal SQL error usually rolls back the transaction, but an interruption around commit can leave uncertainty. Do not delete the marker or run the SQL again without determining what happened.

If status is applied, the migration committed. After correcting the startup issue, the same unchanged release can be resumed with the command below, omitting --migration. Use it only after the recorded release and outcome have been checked:

```bash
sudo python3 "$HOME/$release/ops/planner_server.py" deploy \
  "$HOME/$release" --resume-migrated
```

If correcting the problem requires a different release, get a tailored recovery plan. The resume flag is intentionally restricted to the same release. A final-backup failure after deployment state is saved is a different case; see section 8.

<!-- page -->

# 8 Diagnose a failed update

## Collect the state before retrying

Run these read-only commands in Ubuntu. Save their output and the original error. Logs can include personal data, so review before sharing them. Never share passwords, authentication tokens or private configuration files.

```bash
readlink -f /opt/planner/current
sudo cat /var/lib/planner/deployment.json
sudo systemctl status planner-web planner-api --no-pager -l
sudo journalctl -u planner-web -u planner-api -n 100 --no-pager
sudo cat /var/lib/planner/last-backup.json
```

If migration was involved, also inspect pending-migration.json as described in section 7. If SSH disconnected, inspect the running administrator process before retrying:

```bash
ps -eo pid,etime,args | grep '[p]lanner_server.py'
```

The installer uses a lock to prevent simultaneous operations. A second command waiting on that lock is not a reason to kill the first one. Reconnecting does not tell you whether the original deployment finished or stopped.

## Interpret the stage of failure

**Build, transfer or package verification failure:** the new version is not ready. Fix it and rebuild or re-upload. Do not bypass manifest verification or reuse a release name for changed contents.

**Schema changed:** the installed database is preserved and the app has not been stopped by this check. Obtain the correct migration and follow sections 6 and 7.

**Pre-update backup failure:** the installer attempts to restart the previous services. Confirm they are active, then fix the backup issue. Do not remove the backup requirement to get an update through.

**App-only startup or health failure:** the installer attempts to return to the previous release. Check both the current path and service status; rollback is an attempted recovery, not proof of success. Keep the failed release for diagnosis.

**Migration or post-migration startup failure:** services remain stopped. Follow section 7. Do not start an older app against a changed schema without checking compatibility.

**Final backup failure:** the new app and deployment state may already be installed even though the command failed. Check the state first, fix the backup cause, run backup and check, and confirm timers are enabled. A later deployment retry is an update without initial-import arguments or a migration already applied.

**Website unavailable despite active services:** check Tailscale on the device, tailscale serve status, the access policy and logs. For repeated request errors or certificate errors, investigate the API, SQL connection and shared login-key permissions; do not disable TLS validation.

<!-- page -->

# 9 Manage and recover backups

## Check and create backups in Ubuntu

```bash
sudo python3 /opt/planner/current/ops/planner_server.py backup
sudo cat /var/lib/planner/last-backup.json
sudo rclone lsf personal:PlannerBackups --config /etc/planner/rclone.conf
sudo systemctl list-timers 'planner-*' --no-pager
```

Each successful backup verifies SQL checksums, restores a disposable database, runs DBCC CHECKDB, encrypts a recovery archive, uploads it to OneDrive, then downloads and hashes the encrypted file to verify the remote copy. This does not prove that your privately stored recovery key can decrypt it; rehearse that separately.

The timer runs around 03:00 UTC with up to 15 minutes of random delay. That is around 04:00 during UK summer time and 03:00 during winter time. Missed runs can run after startup. The health check reports a backup older than 30 hours. Failure logs are not automatic email or phone alerts.

The server keeps the latest 14 local encrypted archives after successful verification. OneDrive copies have no automatic deletion policy. Monitor storage and retain a useful history, including backups before database changes. Do not bulk-delete old backups until recovery has been tested.

## Download and test an encrypted archive on the PC

Use the OneDrive website to download the exact .tar.age file recorded in last-backup.json into a private local folder. Compare its SHA256 with the recorded sha256 using Get-FileHash. Keep the recovery key outside OneDrive and retain a second independent copy.

Install age if it is not already installed on your PC; the command below is from the age project's official installation instructions. Then reopen PowerShell if needed.

```powershell
winget install --id FiloSottile.age --exact
```

In a private local folder outside the source repository and cloud sync, use the actual downloaded filename. Choose a new output filename each time because decryption can overwrite an existing output.

```powershell
$backupFile = 'C:\PRIVATE_FOLDER\ACTUAL_BACKUP.tar.age'
$recoveryKey = Join-Path $env:USERPROFILE '.ssh\planner-recovery-key.txt'
$outputFile = 'C:\PRIVATE_FOLDER\recovery-check.tar.gz'
Get-FileHash -Algorithm SHA256 -LiteralPath $backupFile
age --decrypt -i $recoveryKey -o $outputFile $backupFile
```

Replace PRIVATE_FOLDER and ACTUAL_BACKUP before running. A successful decrypt tests that the key matches. List the archive with tar -tzf "$outputFile". It should contain database/PlannerDb.bak, database/inventory.json, release and protected configuration directories. The decrypted archive contains passwords and personal data; protect it and remove it after the rehearsal. Listing files is not a full database restore rehearsal; complete that on an isolated SQL Server with the matching release before relying on disaster recovery.

<!-- page -->

# 10 Return to an earlier version or recover a server

## Returning to an earlier app with the same database

Use this route only after confirming there was no database migration, no pending migration marker, and the earlier app is compatible with current records. A matching fingerprint is necessary but not a complete compatibility test. Record changes made since the update, because reverting program files does not undo them.

The installer may already have returned to the previous app after a startup failure. Check readlink -f /opt/planner/current first. To deliberately return to a retained, compatible release, identify its real name from /var/lib/planner/deployment.json and the releases directory.

In Ubuntu, replace the placeholder and inspect its manifest:

```bash
previous='REPLACE_WITH_KNOWN_WORKING_RELEASE'
sudo cat "/opt/planner/releases/$previous/release.json"
```

After the compatibility check, use the currently installed deployment tool to deploy that retained package. This makes a fresh pre-change backup and runs the normal checks:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py deploy \
  "/opt/planner/releases/$previous"
```

If it reports a schema mismatch, stop. Do not edit hashes, force a symlink switch or apply an invented downgrade. After success, repeat the app and phone checks. There is no general one-command database rollback.

## Recovering after a database change or server loss

Choose the correct recovery archive: for a failed migration, normally the backup made immediately before that migration. Restoring an older backup loses records created after its snapshot unless a separate recovery plan preserves them. Decide the recovery point before acting.

1. Preserve the current server and error evidence where possible. Keep the original archive and private recovery key safe.
2. Decrypt the selected archive on a trusted recovery machine. Treat extracted configuration files and the database as secrets.
3. Restore and test on a new isolated SQL Server or VPS first. SQL Server must support the backup's version; do not assume an older LocalDB can restore a SQL Server 2025 backup.
4. For a replacement VPS, follow deploy/README.md for bootstrap, private networking, certificates, backup destination and configuration. Use the archived release with its database backup and inventory for the initial restore into an empty database.
5. Compare records, test account isolation and sign-in, then complete phone and backup tests before switching everyday use to the replacement server.

Get a reviewed recovery plan for this route. The restore helper intentionally refuses to overwrite an existing database. Do not drop live PlannerDb to bypass that protection. Fresh-server setup creates new SQL credentials; never copy the old administrator.json over the new one. Existing user accounts are in the restored database, and signing in again is normally sufficient.

<!-- page -->

# 11 Maintain the server between releases

## Monthly maintenance and reboots

Check backups and free disk space regularly. Ubuntu security updates were configured without automatic reboots. During a quiet period, take a verified backup, then apply package updates. Run commands one at a time and stop if backup fails.

```bash
sudo python3 /opt/planner/current/ops/planner_server.py backup
sudo apt-get update
sudo apt-get upgrade
```

Review the package upgrade prompt. Do not perform an Ubuntu distribution upgrade as routine maintenance: the deployment package targets Ubuntu 24.04 and its supported SQL Server repository. When the upgrades finish and you are ready for a brief outage:

```bash
sudo reboot
```

SSH disconnecting is expected. After a few minutes, reconnect with the usual private SSH command, run check, inspect tailscale serve status and test a saved entry on the phone. Keep OVH console access available if private networking fails.

## Known setup issue with SQL backup access

The first deployment exposed a parent-directory permissions problem, fixed on your server. Future builds include the local installer correction. If SQL error 3201 recurs, inspect the underlying operating-system error rather than assuming corruption:

```bash
sudo namei -l /var/opt/mssql/backup/planner
sudo tail -n 100 /var/opt/mssql/log/errorlog
```

For the specific confirmed case where the backup parent is root-only, its intended repair is chown root:mssql /var/opt/mssql/backup and chmod 750 /var/opt/mssql/backup, both with sudo. Do not recursively loosen SQL directory permissions. Read the actual error before retrying.

## Accounts and persistent settings

Your app account, SSH key, Ubuntu password, OneDrive authorisation and age recovery key serve different purposes. Store them securely. To reset a Planner password, use the server's account tool; it prompts privately:

```bash
sudo python3 /opt/planner/current/ops/planner_server.py account reset-password YOUR_USERNAME
```

Production settings live under /etc/planner; login keys live under /var/lib/planner/keys. Updates preserve them. A new required setting needs an explicit configuration change plan; changing local appsettings does not automatically change production. Do not regenerate the keyring to fix sign-in problems.

Keep OneDrive credentials valid, monitor its quota and retain the recovery key separately. Check OVH renewal arrangements, Tailscale device access and the server's node-key expiry. Certificate renewal is scheduled; investigate failed timers instead of bypassing certificate validation. Avoid deleting retained releases, backup archives or temporary restore databases without identifying why they exist and what still depends on them.

<!-- page -->

# 12 Deployment record and references

## Copy this record for each update

| Field | Record |
|---|---|
| Date and feature | |
| Source branch and commit or saved source version | |
| New release ID and archive SHA256 | |
| Previous installed release | |
| Database change required | Yes or no |
| Migration filename and SHA256 | Not applicable or exact file |
| Production configuration changes | |
| Pre-update backup filename | |
| Final verified backup filename | |
| Server check and phone tests | |
| Result and any follow-up fixes | |

## Commands to keep nearby

All of these run in Ubuntu:

```bash
readlink -f /opt/planner/current
sudo python3 /opt/planner/current/ops/planner_server.py check
sudo python3 /opt/planner/current/ops/planner_server.py backup
sudo journalctl -u planner-web -u planner-api -n 100 --no-pager
sudo journalctl -u planner-backup --since yesterday --no-pager
tailscale serve status
df -h
```

## Project reference files

The guide describes the scripts reviewed on 29 September 2026. If a later feature changes deployment behaviour, update this handbook alongside that change. Paths below are relative to C:\CODING PROJECTS\MVC web app\Planner.

- deploy/Build-Release.ps1 builds and fingerprints releases.
- deploy/planner_server.py implements updates, backups, checks and recovery guards.
- Planner.Deployment/Program.cs implements database restore, migration and permission checks.
- deploy/systemd contains service and timer definitions.
- deploy/README.md contains first-installation and new-server recovery instructions.
- deploy/UPDATE-GUIDE.md is the copyable text version of this handbook.

## Official supporting references

- Tailscale Serve and persistence: https://tailscale.com/docs/reference/tailscale-cli/serve
- age encryption and installation: https://github.com/FiloSottile/age
- SQL Server restore to a new location: https://learn.microsoft.com/en-us/sql/relational-databases/backup-restore/restore-a-database-to-a-new-location-sql-server?view=sql-server-ver17

These references explain the underlying tools. The project scripts govern Planner's actual deployment sequence and restrictions.
