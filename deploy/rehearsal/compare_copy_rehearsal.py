#!/usr/bin/env python3
"""Restore a restricted baseline and compare existing values without printing personal data."""
import fcntl
import hashlib
import json
import os
import platform
import pwd
import re
import stat
import subprocess
import sys
from pathlib import Path, PurePosixPath


def fail(message):
    raise ValueError(message)


def private_directory(path, owner):
    if path.is_symlink() or not path.is_dir():
        fail('A private rehearsal directory is missing or linked.')
    info = path.stat()
    if info.st_uid != owner or info.st_mode & 0o077:
        fail('A rehearsal directory is not private or has an unexpected owner.')


def verify_kit(kit, expected_hash, owner=0):
    private_directory(kit, owner)
    manifest_path = kit / 'manifest.json'
    if manifest_path.is_symlink() or not manifest_path.is_file():
        fail('The comparison manifest is missing.')
    contents = manifest_path.read_bytes()
    if hashlib.sha256(contents).hexdigest() != expected_hash:
        fail('The comparison manifest checksum does not match.')
    expected = json.loads(contents).get('files')
    if not isinstance(expected, dict) or not expected:
        fail('The comparison manifest is invalid.')
    actual = {}
    for path in kit.rglob('*'):
        if path.is_symlink():
            fail('The comparison kit contains a symbolic link.')
        info = path.stat()
        if info.st_uid != owner or info.st_mode & 0o022:
            fail('The comparison kit has unexpected ownership or permissions.')
        if path.is_file() and path != manifest_path:
            relative = path.relative_to(kit).as_posix()
            candidate = PurePosixPath(relative)
            if candidate.is_absolute() or '..' in candidate.parts or '\\' in relative:
                fail('The comparison kit contains an unsafe path.')
            with path.open('rb') as stream:
                actual[relative] = hashlib.file_digest(stream, 'sha256').hexdigest()
    if actual != expected or 'compare/Planner.RehearsalCompare.dll' not in expected:
        fail('The comparison kit does not match its manifest.')


def administrator_environment():
    path = Path('/etc/planner/administrator.json')
    if path.is_symlink() or not path.is_file():
        fail('The administrator configuration is unavailable.')
    info = path.stat()
    if info.st_uid != 0 or info.st_mode & 0o077:
        fail('The administrator configuration permissions are unexpected.')
    password = json.loads(path.read_text())['saPassword']
    if not isinstance(password, str) or not password:
        fail('The administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    environment = dict(os.environ)
    environment['PLANNER_ADMIN_CONNECTION'] = (
        'Server=tcp:localhost,1433;Database=master;User ID=sa;Password=' + quoted
        + ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20'
    )
    return environment


def prepare_baseline_directory(stamp, mssql):
    backup_directory = Path('/var/opt/mssql/backup/planner-rehearsals') / stamp
    data_base = Path('/var/opt/mssql/data/planner-rehearsals')
    private_directory(backup_directory, mssql.pw_uid)
    private_directory(data_base, mssql.pw_uid)
    if backup_directory.stat().st_gid != mssql.pw_gid or data_base.stat().st_gid != mssql.pw_gid:
        fail('A rehearsal directory has an unexpected group.')
    backup = backup_directory / 'rehearsal-source.bak'
    if backup.is_symlink() or not backup.is_file() or backup.stat().st_uid != mssql.pw_uid:
        fail('The retained rehearsal backup is missing or unsafe.')
    directory = data_base / (stamp + '-baseline')
    if os.path.lexists(directory):
        fail('The baseline data directory already exists.')
    directory.mkdir(mode=0o700)
    os.chown(directory, mssql.pw_uid, mssql.pw_gid)
    private_directory(directory, mssql.pw_uid)
    if directory.stat().st_gid != mssql.pw_gid:
        fail('The baseline data directory has an unexpected group.')
    return backup, directory


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed tool as root on the Ubuntu server.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified manifest SHA-256 and the rehearsal timestamp.')
    kit = Path(__file__).resolve().parent
    verify_kit(kit, sys.argv[1])
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        for service in ('mssql-server', 'planner-api', 'planner-web', 'planner-demo-api', 'planner-demo-web', 'caddy'):
            if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
                fail('A required service is not active: ' + service)
        memory = Path('/proc/meminfo').read_text()
        available = re.search(r'^MemAvailable:\s+(\d+)\s+kB$', memory, re.MULTILINE)
        if not available or int(available.group(1)) < 2 * 1024 * 1024:
            fail('At least 2 GiB of available memory is required. Stop here.')
        environment = administrator_environment()
        backup, data_directory = prepare_baseline_directory(sys.argv[2], pwd.getpwnam('mssql'))
        target = 'Planner_Rehearsal_' + sys.argv[2] + '_CopyTest'
        print('Restoring a restricted baseline and comparing existing values.', flush=True)
        try:
            result = subprocess.run(['/usr/bin/dotnet', str(kit / 'compare/Planner.RehearsalCompare.dll'),
                                     target, str(backup), str(data_directory)], env=environment,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=1200)
        except (OSError, subprocess.TimeoutExpired):
            fail('The comparison did not complete; retain both copies and the backup.')
        if result.returncode:
            message = result.stderr.decode('utf-8', errors='replace').strip()
            if message in ('Existing planner or account values differ; retain the copies.',
                           'Some existing owner records could not be covered; retain the copies.'):
                fail(message)
            if re.fullmatch(r'Rehearsal comparison failed \(SQL [0-9]+\)\. Retain the backup and copies\.', message):
                fail(message)
            fail('The comparison did not complete; retain both copies and the backup.')
        print('Existing planner and account values matched across all covered tables and owners.')
        print('Restricted baseline retained: Planner_Rehearsal_' + sys.argv[2] + '_BaselineTest')
        print('The live planner database and services were not changed.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The comparison could not complete; retain all created files and databases.', file=sys.stderr)
        sys.exit(1)
