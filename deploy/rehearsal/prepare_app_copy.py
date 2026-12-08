#!/usr/bin/env python3
"""Prepare a retained restricted app copy; never start the app or open the database."""
import fcntl
import hashlib
import json
import os
import platform
import pwd
import re
import shutil
import stat
import subprocess
import sys
from pathlib import Path

DEPENDENCIES = Path('/opt/planner-copy-compare-20261208-v1/unpacked/planner-copy-compare-20261208-v1')
DEPENDENCY_MANIFEST = '61f1d426d218a3fb7e2b8c8b7f8e70857b903079e8d099d966ae5ea61048f664'
BACKUP_BASE = Path('/var/opt/mssql/backup/planner-rehearsals')
DATA_BASE = Path('/var/opt/mssql/data/planner-rehearsals')
RUN_BASE = Path('/opt')


def fail(message):
    raise ValueError(message)


def check_directory(path, owner, private=False):
    if path.is_symlink() or not path.is_dir():
        fail('A required directory is missing or linked.')
    info = path.stat()
    if info.st_uid != owner or info.st_mode & (0o077 if private else 0o022):
        fail('A required directory has unexpected ownership or permissions.')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def verify_kit(kit, expected_hash, required, owner=0):
    check_directory(kit, owner, private=True)
    manifest_file = kit / 'manifest.json'
    if manifest_file.is_symlink() or not manifest_file.is_file() or digest(manifest_file) != expected_hash:
        fail('A rehearsal kit manifest is missing or changed.')
    manifest = json.loads(manifest_file.read_text())
    expected = manifest.get('files')
    if not isinstance(expected, dict) or not required.issubset(expected):
        fail('A rehearsal kit manifest is incomplete.')
    actual = {}
    for path in kit.rglob('*'):
        if path.is_symlink():
            fail('A rehearsal kit contains a symbolic link.')
        info = path.stat()
        if info.st_uid != owner or info.st_mode & 0o022 or not (path.is_dir() or path.is_file()):
            fail('A rehearsal kit has unexpected ownership, permissions or file types.')
        if path.is_file() and path != manifest_file:
            actual[path.relative_to(kit).as_posix()] = digest(path)
    if actual != expected:
        fail('A rehearsal kit does not match its manifest.')
    return manifest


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


def prepare_directories(stamp, mssql):
    for base in (BACKUP_BASE, DATA_BASE, RUN_BASE):
        for directory in (base, *base.parents):
            if directory.is_symlink():
                fail('A rehearsal path contains a symbolic link.')
    check_directory(BACKUP_BASE, mssql.pw_uid, private=True)
    check_directory(DATA_BASE, mssql.pw_uid, private=True)
    if BACKUP_BASE.stat().st_gid != mssql.pw_gid or DATA_BASE.stat().st_gid != mssql.pw_gid:
        fail('A rehearsal directory has an unexpected group.')
    check_directory(RUN_BASE, 0)
    backup = BACKUP_BASE / (stamp + '-app')
    data = DATA_BASE / (stamp + '-app')
    runtime = RUN_BASE / ('planner-app-copy-run-' + stamp)
    if any(os.path.lexists(path) for path in (backup, data, runtime)):
        fail('An app-copy directory already exists. Stop here.')
    for path in (backup, data):
        path.mkdir(mode=0o700)
        os.chown(path, mssql.pw_uid, mssql.pw_gid)
        check_directory(path, mssql.pw_uid, private=True)
        if path.stat().st_gid != mssql.pw_gid:
            fail('An app-copy directory has an unexpected group.')
    runtime.mkdir(mode=0o700)
    check_directory(runtime, 0, private=True)
    return backup, data, runtime


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed tool as root on the Ubuntu server.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified manifest SHA-256 and source rehearsal timestamp.')
    kit = Path(__file__).absolute().parent
    for base in (kit, DEPENDENCIES):
        for directory in (base, *base.parents):
            if directory.is_symlink():
                fail('A rehearsal kit path contains a symbolic link.')
    for directory in (kit.parent, DEPENDENCIES.parent.parent, DEPENDENCIES.parent):
        check_directory(directory, 0)
    verify_kit(kit, sys.argv[1], {'prepare_app_copy.py', 'appcopy/Planner.RehearsalAppCopy.dll'})
    dependency_manifest = verify_kit(DEPENDENCIES, DEPENDENCY_MANIFEST, {
        'compare/Planner.RehearsalCompare.dll', 'compare/Planner.RehearsalCompare.deps.json',
        'compare/Planner.RehearsalCompare.runtimeconfig.json',
    })
    if dependency_manifest.get('commit') != '83b7ad59eb603df2da2e1be6a947e56c43a94b61':
        fail('The dependency kit commit changed.')
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        if subprocess.run(['systemctl', 'is-active', '--quiet', 'mssql-server'], timeout=10).returncode:
            fail('SQL Server is not active.')
        available = re.search(r'^MemAvailable:\s+(\d+)\s+kB$', Path('/proc/meminfo').read_text(), re.MULTILINE)
        if not available or int(available.group(1)) < 2 * 1024 * 1024:
            fail('At least 2 GiB of available memory is required.')
        environment = administrator_environment()
        backup, data, runtime = prepare_directories(sys.argv[2], pwd.getpwnam('mssql'))
        shutil.copytree(DEPENDENCIES / 'compare', runtime / 'compare')
        tool = runtime / 'compare/Planner.RehearsalAppCopy.dll'
        with (kit / 'appcopy/Planner.RehearsalAppCopy.dll').open('rb') as incoming, tool.open('xb') as outgoing:
            shutil.copyfileobj(incoming, outgoing)
        if digest(tool) != digest(kit / 'appcopy/Planner.RehearsalAppCopy.dll'):
            fail('The private application-copy tool changed.')
        command = ['/usr/bin/dotnet', 'exec', '--depsfile', str(runtime / 'compare/Planner.RehearsalCompare.deps.json'),
                   '--runtimeconfig', str(runtime / 'compare/Planner.RehearsalCompare.runtimeconfig.json'), str(tool),
                   'Planner_Rehearsal_' + sys.argv[2] + '_CopyTest', str(backup), str(data)]
        print('Backing up the restricted rehearsal and creating a separate restricted app copy.', flush=True)
        try:
            result = subprocess.run(command, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=1200)
        except (OSError, subprocess.TimeoutExpired):
            fail('The app-copy preparation did not complete; retain all files and databases.')
        if result.returncode:
            message = result.stderr.decode('utf-8', errors='replace').strip()
            if re.fullmatch(r'App-copy preparation failed \(SQL -?[0-9]+\)\. Retain the backup and any copy\.', message):
                fail(message)
            fail('The app-copy preparation did not complete; retain all files and databases.')
        expected = ('Checksum-verified rehearsal backup and restricted application copy created and retained.\n'
                    'Application copy: Planner_Rehearsal_' + sys.argv[2] + '_AppTest\n'
                    'The live planner and original rehearsal copy were not changed.')
        if result.stdout.decode('utf-8', errors='replace').strip() != expected:
            fail('Unexpected tool output; retain all files and databases.')
        print(expected)
        print('Private backup directory retained:', backup)
        print('The application copy remains restricted; no app services were started.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The app-copy preparation did not complete; retain all files and databases.', file=sys.stderr)
        sys.exit(1)
