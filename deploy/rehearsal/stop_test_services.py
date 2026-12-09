#!/usr/bin/env python3
"""Stop only named rehearsal services and disable their pinned SQL logins."""
import fcntl
import hashlib
import json
import os
import platform
import re
import stat
import subprocess
import sys
from pathlib import Path


def fail(message):
    raise ValueError(message)


def private_file(path, owner=0):
    if path.is_symlink() or not path.is_file():
        fail('A protected guard file is missing or linked.')
    info = path.stat()
    if info.st_uid != owner or info.st_mode & 0o077:
        fail('A protected guard file has unexpected ownership or permissions.')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def verify_ancestors(parent):
    for directory in (parent, *parent.parents):
        if directory.is_symlink() or not directory.is_dir():
            fail('A guard kit directory is missing or linked.')
        info = directory.stat()
        if info.st_uid != 0 or info.st_mode & 0o022:
            fail('A guard kit directory has unexpected permissions.')


def verify_kit(kit, expected, owner=0):
    verify_ancestors(kit.parent)
    if kit.is_symlink() or not kit.is_dir() or kit.stat().st_uid != owner or kit.stat().st_mode & 0o077:
        fail('The guard kit is not private.')
    manifest_path = kit / 'manifest.json'
    private_file(manifest_path, owner)
    if digest(manifest_path) != expected:
        fail('The guard manifest changed.')
    expected_files = json.loads(manifest_path.read_text()).get('files')
    required = {'stop_test_services.py', 'runtime/Planner.RehearsalLoginGuard.dll',
                'runtime/Planner.RehearsalLoginGuard.deps.json', 'runtime/Planner.RehearsalLoginGuard.runtimeconfig.json'}
    if not isinstance(expected_files, dict) or not required.issubset(expected_files):
        fail('The guard manifest is incomplete.')
    actual = {}
    for path in kit.rglob('*'):
        if path.is_symlink():
            fail('The guard kit contains a symbolic link.')
        info = path.stat()
        if info.st_uid != owner or info.st_mode & 0o022 or not (path.is_file() or path.is_dir()):
            fail('The guard kit has unexpected ownership, permissions or file types.')
        if path.is_file() and path != manifest_path:
            actual[path.relative_to(kit).as_posix()] = digest(path)
    if actual != expected_files:
        fail('The guard kit files changed.')


def service_names(stamp):
    if not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', stamp):
        fail('The rehearsal timestamp is invalid.')
    return [(f'planner-rehearsal-{part}-{stamp}.service', f'Planner isolated rehearsal {part} {stamp}')
            for part in ('proxy', 'web', 'api')]


def stop_managed_services(stamp, runner=subprocess.run):
    """Stop only loaded units carrying the exact rehearsal description; attempt all units."""
    ok = True
    for unit, description in service_names(stamp):
        try:
            state = runner(['/usr/bin/systemctl', 'show', unit, '-p', 'LoadState', '--value'],
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
            load_state = state.stdout.strip()
            if load_state == 'not-found':
                continue
            if state.returncode or load_state != 'loaded':
                ok = False
                continue
            details = runner(['/usr/bin/systemctl', 'show', unit, '-p', 'Description', '--value'],
                             stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
            if details.returncode or details.stdout.strip() != description:
                ok = False
                continue
            if runner(['/usr/bin/systemctl', 'stop', unit], stdout=subprocess.PIPE,
                      stderr=subprocess.PIPE, timeout=60).returncode:
                ok = False
        except (OSError, subprocess.SubprocessError):
            ok = False
    return ok


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run the rehearsal shutdown guard as root on Ubuntu.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]):
        fail('Supply the verified guard manifest and rehearsal timestamp.')
    stamp = sys.argv[2]
    service_names(stamp)
    # Stop matching test services even if later integrity or SQL checks fail.
    stopped = stop_managed_services(stamp)
    kit = Path(__file__).absolute().parent
    verify_kit(kit, sys.argv[1])
    identity = Path('/opt/planner-login-rehearsals') / stamp / 'guard-identities.json'
    for directory in (identity.parent, identity.parent.parent):
        if directory.is_symlink() or not directory.is_dir() or directory.stat().st_uid != 0 or directory.stat().st_mode & 0o022:
            fail('The rehearsal identity directory is unsafe.')
    private_file(identity)
    pins = json.loads(identity.read_text())
    if set(pins) != {'webSidSha256', 'apiSidSha256'} or not all(
            isinstance(value, str) and re.fullmatch(r'[0-9a-f]{64}', value) for value in pins.values()):
        fail('The pinned rehearsal identities are invalid.')
    admin = Path('/etc/planner/administrator.json')
    private_file(admin)
    password = json.loads(admin.read_text())['saPassword']
    if not isinstance(password, str) or not password:
        fail('The administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    environment = {'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8',
                   'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                   'PLANNER_ADMIN_CONNECTION': 'Server=tcp:localhost,1433;Database=master;User ID=sa;Password='
                       + quoted + ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20',
                   'PLANNER_REHEARSAL_WEB_SID_SHA256': pins['webSidSha256'],
                   'PLANNER_REHEARSAL_API_SID_SHA256': pins['apiSidSha256']}
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        command = ['/usr/bin/dotnet', str(kit / 'runtime/Planner.RehearsalLoginGuard.dll'),
                   'disable', 'Planner_Rehearsal_' + stamp + '_AppTest']
        try:
            result = subprocess.run(command, env=environment, stdout=subprocess.PIPE,
                                    stderr=subprocess.PIPE, timeout=120)
        except (OSError, subprocess.TimeoutExpired):
            fail('Rehearsal login shutdown did not complete.')
        expected = 'Both pinned rehearsal SQL logins are disabled and have no active sessions.'
        if result.returncode or result.stdout.decode('utf-8', errors='replace').strip() != expected:
            fail('Rehearsal login shutdown needs attention; the guard will retry.')
        if not stopped:
            fail('A rehearsal service could not be verified or stopped; the logins are disabled.')
        print('Rehearsal services stopped; both pinned test SQL logins are disabled.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'Rehearsal shutdown did not complete; the guard will retry.', file=sys.stderr)
        sys.exit(1)
