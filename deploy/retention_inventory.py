"""Build a read-only retention inventory from local receipts and OneDrive filenames.

This does not prove that a remote file has remained unchanged since its receipt was
written. A future cleanup executor must independently reverify remote bytes before
any deletion. Unknown, incomplete and legacy archives are always unverified.
"""
import datetime as dt
import hashlib
import json
import os
import re
import stat
import subprocess
from pathlib import Path

NAME = re.compile(r'^planner-(?:retained-)?(20\d{6}T\d{6}Z)-[a-f0-9]+\.tar\.age$')
SHA = re.compile(r'^[a-f0-9]{64}$')
PROTECTED = frozenset({
    'planner-retained-20261208T152146Z-cba6f73b7e2e.tar.age',
    'planner-retained-20261208T195457Z-d1ef92e39ea3.tar.age',
    'planner-retained-20261208T211916Z-d87a3ee48107.tar.age',
    'planner-retained-20261209T042947Z-66d223c3ac7a.tar.age',
})


def private_file(path):
    if path.is_symlink() or not path.is_file(): return False
    info = path.stat()
    return os.name == 'nt' or (info.st_uid == 0 and not stat.S_IMODE(info.st_mode) & 0o077)


def inventory(base, remote_names, as_of):
    """Return records suitable for retention_plan.plan and a separate location map."""
    base = Path(base)
    if base.is_symlink() or not base.is_dir(): raise ValueError('Backup directory is missing or linked.')
    info = base.stat()
    if os.name != 'nt' and (info.st_uid != 0 or stat.S_IMODE(info.st_mode) & 0o077):
        raise ValueError('Backup directory is not private.')
    if not isinstance(remote_names, (list, set, tuple)) or any(not isinstance(n, str) or '/' in n or '\\' in n for n in remote_names):
        raise ValueError('Remote listing contains invalid names.')
    remote = set(remote_names)
    # Limit inspection to root-owned directories immediately under the trusted backup base.
    local, evidence = set(), {}
    for item in base.iterdir():
        if item.is_symlink(): continue
        candidates = [item] if item.is_file() else list(item.iterdir()) if item.is_dir() else []
        if item.is_dir():
            directory_info = item.stat()
            if os.name != 'nt' and (directory_info.st_uid != 0 or stat.S_IMODE(directory_info.st_mode) & 0o077):
                continue
        for path in candidates:
            if path.name.endswith('.tar.age') and private_file(path): local.add(path.name)
        if not item.is_dir(): continue
        for receipt_name in ('receipt.json', 'local-receipt.json'):
            receipt_path = item / receipt_name
            if not private_file(receipt_path): continue
            try:
                receipt = json.loads(receipt_path.read_text())
                name, expected = receipt['archive'], receipt['archiveSha256']
                if not isinstance(name, str) or not NAME.fullmatch(name) or not isinstance(expected, str) or not SHA.fullmatch(expected): continue
                if receipt_name == 'local-receipt.json':
                    remote_receipt = item / 'remote-receipt.json'
                    if not private_file(remote_receipt): continue
                    matched = json.loads(remote_receipt.read_text())
                    if matched.get('archive') != name or matched.get('archiveSha256') != expected: continue
                archive = item / name
                if os.path.lexists(archive):
                    if not private_file(archive): continue
                    with archive.open('rb') as stream:
                        if hashlib.file_digest(stream, 'sha256').hexdigest() != expected: continue
                if name in evidence and evidence[name] != expected: raise ValueError('Conflicting receipts for an archive.')
                evidence[name] = expected
            except (KeyError, TypeError, json.JSONDecodeError, OSError):
                continue
    backups, locations = [], {}
    for name in sorted(local | remote):
        match = NAME.fullmatch(name)
        if not match: continue
        try: created = dt.datetime.strptime(match.group(1), '%Y%m%dT%H%M%SZ').replace(tzinfo=dt.timezone.utc)
        except ValueError: continue
        backups.append({'id': name, 'createdAt': created.isoformat(), 'verified': name in evidence and name in remote,
                        'protected': name in PROTECTED})
        locations[name] = {'local': name in local, 'remote': name in remote}
    return {'asOf': as_of, 'backups': backups, 'locations': locations}


def main():
    if os.name == 'nt' or os.geteuid() != 0: raise ValueError('The production inventory requires root on Linux.')
    command = ['/usr/bin/rclone', 'lsf', '--files-only', '--config', '/etc/planner/rclone.conf', 'personal:PlannerBackups']
    result = subprocess.run(command, capture_output=True, text=True, timeout=120, check=True)
    result = inventory('/var/backups/planner', result.stdout.splitlines(), dt.datetime.now(dt.timezone.utc).isoformat())
    print(json.dumps(result, sort_keys=True))


if __name__ == '__main__': main()
