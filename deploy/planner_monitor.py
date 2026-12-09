#!/usr/bin/env python3
"""Check free disk space and the age of the last verified Planner backup.

The command reports a JSON status to stdout and returns nonzero for warning or
critical conditions. It does not contact external services or delete anything.
"""
import datetime as dt
import json
import shutil
import subprocess
import sys
from pathlib import Path
import monitor_mail

BACKUP_RECORD = Path('/var/lib/planner/last-backup.json')
FILESYSTEMS = {'planner': Path('/opt/planner'), 'sql': Path('/var/opt/mssql/data')}


def evaluate(filesystems, backup_record, now, backup_result='success'):
    if now.tzinfo is None or now.utcoffset() is None:
        raise ValueError('Current time must have a timezone.')
    alerts, details = [], {}
    if backup_result != 'success':
        alerts.append({'code': 'backup-service-failed', 'level': 'critical', 'message': 'The most recent backup service run failed or its status could not be checked.'})
    for name, (total, free) in filesystems.items():
        if total <= 0 or free < 0 or free > total:
            raise ValueError('Invalid disk capacity.')
        percent = 100 * free / total
        details[name] = {'freePercent': round(percent, 2), 'freeBytes': free}
        if percent <= 10:
            alerts.append({'code': name + '-critical', 'level': 'critical', 'message': f'{name} filesystem has {percent:.1f}% free space.'})
        elif percent <= 20:
            alerts.append({'code': name + '-warning', 'level': 'warning', 'message': f'{name} filesystem has {percent:.1f}% free space.'})
    try:
        if not isinstance(backup_record, dict): raise ValueError('Backup record missing.')
        stamp = backup_record['utc']
        if not isinstance(stamp, str): raise ValueError('Invalid backup time.')
        when = dt.datetime.fromisoformat(stamp.replace('Z', '+00:00'))
        if when.tzinfo is None or when.utcoffset() is None or when > now + dt.timedelta(minutes=5):
            raise ValueError('Invalid backup time.')
        if not isinstance(backup_record.get('file'), str) or not backup_record['file'].startswith('planner-retained-'):
            raise ValueError('Invalid backup filename.')
        checksum = backup_record.get('sha256')
        if not isinstance(checksum, str) or len(checksum) != 64 or any(c not in '0123456789abcdef' for c in checksum):
            raise ValueError('Invalid backup checksum.')
        hours = (now - when).total_seconds() / 3600
        details['backupAgeHours'] = round(hours, 2)
        if hours > 30:
            alerts.append({'code': 'backup-stale', 'level': 'critical', 'message': f'Last verified backup is {hours:.1f} hours old.'})
    except (KeyError, TypeError, ValueError, OverflowError):
        alerts.append({'code': 'backup-invalid', 'level': 'critical', 'message': 'The last verified backup record is missing or invalid.'})
    return {'status': 'critical' if any(a['level'] == 'critical' for a in alerts) else 'warning' if alerts else 'ok',
            'checkedAt': now.isoformat(), 'details': details, 'alerts': alerts}


def main():
    try:
        filesystems = {}
        for name, path in FILESYSTEMS.items():
            disk = shutil.disk_usage(path)
            filesystems[name] = (disk.total, disk.free)
        try:
            record = json.loads(BACKUP_RECORD.read_text())
        except (OSError, ValueError):
            record = None
        try:
            service = subprocess.run(['/usr/bin/systemctl', 'show', 'planner-backup.service', '--property=Result', '--value'],
                                     capture_output=True, text=True, timeout=10)
            backup_result = service.stdout.strip() if service.returncode == 0 else 'unavailable'
        except (OSError, subprocess.TimeoutExpired):
            backup_result = 'unavailable'
        result = evaluate(filesystems, record, dt.datetime.now(dt.timezone.utc), backup_result)
    except (OSError, ValueError) as error:
        result = {'status': 'critical', 'alerts': [{'code': 'monitor-failed', 'level': 'critical', 'message': 'Monitoring failed: ' + type(error).__name__}]}
    print(json.dumps(result, sort_keys=True))
    if result['status'] != 'ok':
        try:
            monitor_mail.notify(result)
        except Exception as error:
            # Never print connection details or credential values to the journal.
            print('Alert delivery failed: ' + type(error).__name__, file=sys.stderr)
    else:
        try: monitor_mail.recovered()
        except Exception as error: print('Alert state update failed: ' + type(error).__name__, file=sys.stderr)
    return 0 if result['status'] == 'ok' else 1


if __name__ == '__main__': sys.exit(main())
