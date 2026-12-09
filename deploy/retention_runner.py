#!/usr/bin/env python3
"""Prepare or execute an individually approved encrypted-archive retention plan.

This command is not installed or scheduled. Review its code and the exact candidate
list before use. It never drops SQL databases or removes SQL backups or receipts.
"""
import argparse
import datetime as dt
import fcntl
import json
import os
import re
import stat
import subprocess
from pathlib import Path

from retention_adapter import ArchiveAdapter
from retention_executor import execute, prepare
from retention_inventory import inventory, private_file

BASE = Path('/var/backups/planner')
CONFIG = Path('/etc/planner/rclone.conf')
REMOTE = 'personal:PlannerBackups'
RECORD = Path('/var/lib/planner/last-backup.json')
PLANS = Path('/var/lib/planner-monitor/retention-plans')
LOCK = Path('/run/lock/planner-deployment.lock')
PLAN_NAME = re.compile(r'^review-20\d{6}T\d{6}Z-[a-f0-9]{12}\.json$')


def _private_directory(path):
    if path.is_symlink() or not path.is_dir(): raise ValueError('A private directory is missing or linked.')
    info = path.stat()
    if info.st_uid != 0 or stat.S_IMODE(info.st_mode) & 0o077: raise ValueError('A private directory has unsafe permissions.')


def _recent_success(records, record, status, now):
    if status != 'success' or not isinstance(record, dict): raise ValueError('The last backup did not succeed.')
    when = dt.datetime.fromisoformat(record['utc'].replace('Z', '+00:00'))
    if when.tzinfo is None or not dt.timedelta(0) <= now - when <= dt.timedelta(hours=30):
        raise ValueError('The last verified backup is too old.')
    if not any(item['id'] == record.get('file') and item['verified'] for item in records):
        raise ValueError('The last backup has no matching verified receipt and remote file.')
    if not isinstance(record.get('sha256'), str) or not re.fullmatch(r'[a-f0-9]{64}', record['sha256']):
        raise ValueError('The last backup checksum is invalid.')


def _current_inventory(as_of):
    result = subprocess.run(['/usr/bin/rclone', 'lsf', '--files-only', '--config', str(CONFIG), REMOTE],
                            capture_output=True, text=True, timeout=120, check=True)
    return inventory(BASE, result.stdout.splitlines(), as_of)


def _check_ready(snapshot, now):
    if not private_file(RECORD) or not private_file(CONFIG): raise ValueError('Backup record or remote configuration is unsafe.')
    result = subprocess.run(['/usr/bin/systemctl', 'show', 'planner-backup.service', '--property=Result', '--value'],
                            capture_output=True, text=True, timeout=10, check=True)
    record = json.loads(RECORD.read_text())
    _recent_success(snapshot['backups'], record, result.stdout.strip(), now)
    _, receipt_hash = ArchiveAdapter(BASE, CONFIG, REMOTE)._receipt(record['file'])
    if receipt_hash != record['sha256']: raise ValueError('The latest backup receipt changed.')


def _plan_path(name):
    if not isinstance(name, str) or not PLAN_NAME.fullmatch(name): raise ValueError('Invalid review-plan name.')
    return PLANS / name


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('review', 'apply'))
    parser.add_argument('--plan', help='Previously reviewed plan filename, for apply')
    parser.add_argument('--approval-digest', help='Exact digest approved by the owner, for apply')
    args = parser.parse_args()
    if os.geteuid() != 0: raise ValueError('Run as root on the Planner server.')
    if (args.action == 'review' and (args.plan or args.approval_digest)
            or args.action == 'apply' and (not args.plan or not args.approval_digest)):
        raise ValueError('Review takes no plan; apply requires a plan and its exact approved digest.')
    _private_directory(PLANS)
    fd = os.open(LOCK, os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022: raise ValueError('Unsafe backup lock.')
        fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        now = dt.datetime.now(dt.timezone.utc)
        if args.action == 'review':
            snapshot = _current_inventory(now.isoformat())
            _check_ready(snapshot, now)
            prepared = prepare(snapshot)
            name = 'review-' + now.strftime('%Y%m%dT%H%M%SZ') + '-' + os.urandom(6).hex() + '.json'
            path = _plan_path(name)
            output = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
            with os.fdopen(output, 'w') as stream:
                json.dump({'inventory': snapshot, 'prepared': prepared}, stream, sort_keys=True)
                stream.flush(); os.fsync(stream.fileno())
            print(json.dumps({'plan': name, 'approvalDigest': prepared['approvalDigest'],
                              'anchors': prepared['anchors'], 'actions': prepared['actions']}, indent=2))
            return
        path = _plan_path(args.plan)
        if not private_file(path): raise ValueError('The reviewed plan is missing or unsafe.')
        saved = json.loads(path.read_text())
        if not isinstance(saved, dict) or set(saved) != {'inventory', 'prepared'}: raise ValueError('Invalid review plan.')
        original, prepared = saved['inventory'], saved['prepared']
        fresh = _current_inventory(original['asOf'])
        _check_ready(fresh, now)
        if fresh != original: raise ValueError('The backup inventory changed; prepare a new review.')
        class AuditedAdapter(ArchiveAdapter):
            def delete(self, name, location):
                print('Starting approved archive operation:', location, name, flush=True)
                super().delete(name, location)
                print('Completed approved archive operation:', location, name, flush=True)
        adapter = AuditedAdapter(BASE, CONFIG, REMOTE)
        count = execute(prepared, fresh, args.approval_digest, adapter, now=now)
        print('Completed approved archive operations:', count)


if __name__ == '__main__':
    try: main()
    except Exception as error:
        # Do not print credentials, arbitrary subprocess output or personal planner data.
        print('Retention operation stopped:', type(error).__name__)
        raise SystemExit(1)
