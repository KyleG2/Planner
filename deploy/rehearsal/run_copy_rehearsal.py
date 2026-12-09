#!/usr/bin/env python3
"""Prepare and migrate a restricted SQL copy; never changes live planner data or deletes files."""
import datetime as dt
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

OLD_RELEASE = Path('/opt/planner/releases/planner-day-plan-review-20261011')
OLD_SCHEMA = 'c6c2526b5bfea9d434787abf82d79d2fe954d221cd06dedde4ed59c9a19577c5'
BACKUP_BASE = Path('/var/opt/mssql/backup/planner-rehearsals')
DATA_DIRECTORY = Path('/var/opt/mssql/data')
DATA_BASE = DATA_DIRECTORY / 'planner-rehearsals'


def fail(message):
    raise ValueError(message)


def safe_directory(path, owner, private=False):
    if path.is_symlink() or not path.is_dir():
        fail('A required directory is missing or linked.')
    info = path.stat()
    if info.st_uid != owner or info.st_mode & (0o077 if private else 0o022):
        fail('A required directory has unexpected ownership or permissions.')


def verify_kit(kit, expected_hash, owner=0):
    safe_directory(kit, owner, private=True)
    manifest_path = kit / 'manifest.json'
    if manifest_path.is_symlink() or not manifest_path.is_file():
        fail('The rehearsal manifest is missing.')
    contents = manifest_path.read_bytes()
    if hashlib.sha256(contents).hexdigest() != expected_hash:
        fail('The rehearsal manifest checksum does not match.')
    manifest = json.loads(contents)
    expected = manifest.get('files')
    if not isinstance(expected, dict) or not expected:
        fail('The rehearsal manifest is invalid.')
    actual = {}
    for path in kit.rglob('*'):
        if path.is_symlink():
            fail('The rehearsal kit contains a symbolic link.')
        info = path.stat()
        if info.st_uid != owner or info.st_mode & 0o022:
            fail('The rehearsal kit has unexpected ownership or permissions.')
        if path.is_file() and path != manifest_path:
            relative = path.relative_to(kit).as_posix()
            candidate = PurePosixPath(relative)
            if candidate.is_absolute() or '..' in candidate.parts or '\\' in relative:
                fail('The rehearsal kit contains an unsafe path.')
            with path.open('rb') as stream:
                actual[relative] = hashlib.file_digest(stream, 'sha256').hexdigest()
    if actual != expected:
        fail('The rehearsal kit files do not match the manifest.')
    for required in ('restore/Planner.RehearsalRestore.dll', 'migrate/Planner.RehearsalMigrate.dll',
                     'migration/personal-rehearsal.sql'):
        if required not in expected:
            fail('The rehearsal kit is incomplete.')


def check_live_state():
    current = Path('/opt/planner/current')
    if not current.is_symlink() or current.resolve() != OLD_RELEASE:
        fail('The personal planner release has changed.')
    if json.loads((current / 'release.json').read_text()).get('schema') != OLD_SCHEMA:
        fail('The personal schema fingerprint has changed.')
    if os.path.lexists('/var/lib/planner/pending-migration.json'):
        fail('A personal migration is pending.')
    record = json.loads(Path('/var/lib/planner/last-backup.json').read_text())
    age = dt.datetime.now(dt.timezone.utc) - dt.datetime.fromisoformat(record['utc'])
    if age < dt.timedelta(0) or age > dt.timedelta(hours=30):
        fail('The last recorded verified backup is not recent.')
    for service in ('mssql-server', 'planner-api', 'planner-web', 'planner-demo-api', 'planner-demo-web', 'caddy'):
        if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            fail('A required service is not active: ' + service)
    values = {}
    for line in Path('/proc/meminfo').read_text().splitlines():
        fields = line.split()
        if len(fields) >= 2 and fields[0] == 'MemAvailable:':
            values['available'] = int(fields[1]) * 1024
    if values.get('available', 0) < 2 * 1024**3:
        fail('Less than 2 GiB of memory is currently available.')


def admin_environment():
    path = Path('/etc/planner/administrator.json')
    if path.is_symlink() or not path.is_file():
        fail('The private administrator configuration is unavailable.')
    info = path.stat()
    if info.st_uid != 0 or info.st_mode & 0o077:
        fail('The administrator configuration permissions are unexpected.')
    password = json.loads(path.read_text())['saPassword']
    if not isinstance(password, str) or not password:
        fail('The private administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    environment = dict(os.environ)
    environment['PLANNER_ADMIN_CONNECTION'] = (
        'Server=tcp:localhost,1433;Database=master;User ID=sa;Password=' + quoted
        + ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20'
    )
    return environment


def create_rehearsal_directories(mssql):
    safe_directory(BACKUP_BASE.parent, 0)
    safe_directory(DATA_DIRECTORY, mssql.pw_uid)
    for base in (BACKUP_BASE, DATA_BASE):
        if not os.path.lexists(base):
            base.mkdir(mode=0o700)
            os.chown(base, mssql.pw_uid, mssql.pw_gid)
        safe_directory(base, mssql.pw_uid, private=True)
        if base.stat().st_gid != mssql.pw_gid:
            fail('A rehearsal directory has an unexpected group.')
    stamp = dt.datetime.now(dt.timezone.utc).strftime('%Y%m%d_%H%M%S')
    target = 'Planner_Rehearsal_' + stamp + '_CopyTest'
    backup_directory = BACKUP_BASE / stamp
    data_directory = DATA_BASE / stamp
    if os.path.lexists(backup_directory) or os.path.lexists(data_directory):
        fail('A rehearsal directory with this timestamp already exists.')
    for directory in (backup_directory, data_directory):
        directory.mkdir(mode=0o700)
        os.chown(directory, mssql.pw_uid, mssql.pw_gid)
        safe_directory(directory, mssql.pw_uid, private=True)
        if directory.stat().st_gid != mssql.pw_gid:
            fail('A rehearsal directory has an unexpected group.')
    return target, backup_directory, data_directory


def run_tool(arguments, environment):
    try:
        result = subprocess.run(arguments, env=environment, stdout=subprocess.PIPE,
                                stderr=subprocess.PIPE, timeout=1200)
    except (OSError, subprocess.TimeoutExpired):
        fail('A rehearsal operation did not complete; retain all created files and databases.')
    if result.returncode:
        fail('A rehearsal operation failed; retain all created files and databases for review.')


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed tool as root on the Ubuntu server.')
    if len(sys.argv) != 2 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]):
        fail('Supply the verified rehearsal-manifest SHA-256.')
    kit = Path(__file__).resolve().parent
    verify_kit(kit, sys.argv[1])
    lock_fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(lock_fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        check_live_state()
        environment = admin_environment()
        target, backup_directory, data_directory = create_rehearsal_directories(pwd.getpwnam('mssql'))
        print('Creating a retained, checksum-verified backup and restricted copy.', flush=True)
        run_tool(['/usr/bin/dotnet', str(kit / 'restore/Planner.RehearsalRestore.dll'),
                  'PlannerDb', target, str(backup_directory), str(data_directory)], environment)
        print('Restricted copy created. Testing the migration on the copy only.', flush=True)
        run_tool(['/usr/bin/dotnet', str(kit / 'migrate/Planner.RehearsalMigrate.dll'),
                  target, str(kit / 'migration/personal-rehearsal.sql')], environment)
        check_live_state()
        print('Rehearsal passed owner, account and existing-row-count checks.')
        print('Restricted copy retained:', target)
        print('Private backup directory retained:', backup_directory)
        print('The live planner database and service configuration were not changed.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The rehearsal could not complete; retain all created files and databases.', file=sys.stderr)
        sys.exit(1)
