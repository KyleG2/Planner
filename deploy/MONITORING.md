# Planner monitoring and retention

The production monitor checks both filesystems hourly, the last backup service result and the
age of the latest recorded successful backup. It raises a warning at 20% free space and a
critical alert at 10%, on a failed backup run, or after 30 hours without a verified backup.
The service logs JSON status to the system journal. It sends Gmail alerts when configured,
repeats unresolved alerts at most every 12 hours, and retries failed deliveries at the next
check. If the server or Gmail itself is unreachable it cannot send its own outage alert;
independent external monitoring is a possible future improvement.

Check the current status without changing it:

```bash
systemctl status planner-monitor.timer --no-pager
sudo journalctl -u planner-monitor.service -n 20 --no-pager
systemctl show planner-backup.service -p Result -p ExecMainStatus
```

The service program is installed at `/opt/planner-monitor`; mail configuration is in the
root-only `/etc/planner-monitor/mail.json`, and alert deduplication state is in the root-only
`/var/lib/planner-monitor`. The Gmail app password grants access to the sender's mailbox: use a
separate dedicated sender if practical. Never include the credential in source, shell commands,
screenshots or support messages. Google may revoke app passwords when the account password changes.
The monitoring directories are outside the current Planner recovery archive, so a new server
needs the monitor installed and email configured again.

On a **new** server, after verifying that these destination paths and unit names do not already
exist, an administrator can install the reviewed files from this repository's `deploy` folder:

```bash
sudo install -d -o root -g root -m 0755 /opt/planner-monitor
sudo install -d -o root -g root -m 0700 /etc/planner-monitor /var/lib/planner-monitor
sudo install -o root -g root -m 0644 planner_monitor.py monitor_mail.py configure_monitor_mail.py /opt/planner-monitor/
sudo install -o root -g root -m 0644 systemd/planner-monitor.service systemd/planner-monitor.timer /etc/systemd/system/
sudo systemctl daemon-reload
sudo python3 /opt/planner-monitor/configure_monitor_mail.py
sudo systemctl start planner-monitor.service
sudo systemctl enable --now planner-monitor.timer
```

The commands expect the `mssql` group and the normal Planner backup service and state to exist.
The configuration step prompts for the Gmail sender, recipient and app password without echoing
the password, then sends a test email. Confirm it arrives. Do not run the installation over an
existing monitor: the `install` commands would replace files. Diagnose existing failures instead.

`retention_inventory.py` inventories the trusted local backup tree and configured OneDrive folder
without deleting files. It records past verification, but does not independently re-read remote
bytes. Save its output in a private location and pass it to `retention_plan.py`, a **dry-run only**
planning tool. The inventory has
an `asOf` timestamp and backup entries carrying `id`, `createdAt`, `verified` and `protected`.
It proposes keeping all local archives for seven UTC calendar days, all remote archives for 30
days, and then eight weekly and 12 monthly remote archives;
protected or unverified entries are retained. Use UTC timestamps and independently establish what
was verified at each destination. It does not inspect databases, establish receipts, upload,
delete backups or drop restored databases. Do not infer that a backup can be deleted merely because
its name looks old. The exact cleanup scope and any automatic deletion require separate approval.
`retention_executor.py` contains an approval and revalidation gate. `retention_adapter.py` contains
targeted deletion operations, and `retention_runner.py` prepares a private, exact review plan and
requires its approved digest before applying it. They are tested with fictional data and are not
installed or scheduled. An independent review, a production-equivalent rehearsal and explicit
approval are required before use on actual backups. The runner serializes against Planner backups;
external OneDrive changes do not take that lock, so remote race handling also needs review.
