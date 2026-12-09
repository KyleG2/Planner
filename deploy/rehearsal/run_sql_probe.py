#!/usr/bin/env python3
"""Run a short SQL-only rehearsal under the verified reboot guard and expiry timer."""
import fcntl
import hashlib
import importlib.util
import json
import os
import platform
import re
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
PROBE_KIT = Path('/opt/planner-sql-probe-20261208-v1/unpacked/planner-sql-probe-20261208-v1')
GUARD_KIT = Path('/opt/planner-login-guard-20261208-v1/unpacked/planner-login-guard-20261208-v1')
HELPER_KIT = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1')
GUARD_MANIFEST = '8a44705521933a4e4dd7f0cbe63991a4a214b156ded26d5a34a83dcf6e129236'
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'


def fail(message):
    raise ValueError(message)


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def load_verified(name, path, expected_hash):
    if path.is_symlink() or not path.is_file() or digest(path) != expected_hash:
        fail('A verified rehearsal helper is missing or changed.')
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def show(unit, prop):
    result = subprocess.run(['/usr/bin/systemctl', 'show', unit, '-p', prop, '--value'],
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
    if result.returncode and result.stdout.strip() != 'not-found':
        fail('A systemd unit could not be inspected.')
    return result.stdout.strip()


def verify_timer(timer_base, guard_unit, inspect=show):
    timer = timer_base + '.timer'
    service = timer_base + '.service'
    expected_exec = '{ path=/usr/bin/systemctl ; argv[]=/usr/bin/systemctl start ' + guard_unit + ' ;'
    if (inspect(timer, 'ActiveState') != 'active' or
            inspect(timer, 'Triggers') != service or
            'OnActiveUSec=2min' not in inspect(timer, 'TimersMonotonic') or
            inspect(service, 'Transient') != 'yes' or
            inspect(service, 'FragmentPath') != '/run/systemd/transient/' + service or
            inspect(service, 'DropInPaths') or
            not inspect(service, 'ExecStart').startswith(expected_exec)):
        fail('The rehearsal expiry timer did not match its expected guard action.')


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed probe as root on Ubuntu.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified probe manifest and rehearsal timestamp.')
    manifest_hash, stamp = sys.argv[1:]
    kit = Path(__file__).absolute().parent
    if kit != PROBE_KIT:
        fail('The probe kit path is unexpected.')
    for base in (kit, GUARD_KIT, HELPER_KIT):
        for directory in (base, *base.parents):
            if directory.is_symlink() or not directory.is_dir():
                fail('A rehearsal directory is missing or linked.')
            info = directory.stat()
            if info.st_uid != 0 or info.st_mode & 0o022:
                fail('A rehearsal directory has unexpected permissions.')
    helper = load_verified('verified_copy_helper', HELPER_KIT / 'prepare_app_copy.py', HELPER_HASH)
    helper.verify_kit(kit, manifest_hash, {'run_sql_probe.py', 'runtime/Planner.RehearsalSqlProbe.dll',
                                           'runtime/Planner.RehearsalSqlProbe.deps.json',
                                           'runtime/Planner.RehearsalSqlProbe.runtimeconfig.json'})
    guard_manifest = GUARD_KIT / 'manifest.json'
    if guard_manifest.is_symlink() or not guard_manifest.is_file() or digest(guard_manifest) != GUARD_MANIFEST:
        fail('The guard manifest changed.')
    guard_files = json.loads(guard_manifest.read_text()).get('files', {})
    guard = load_verified('verified_stop_guard', GUARD_KIT / 'stop_test_services.py', guard_files.get('stop_test_services.py'))
    guard.verify_kit(GUARD_KIT, GUARD_MANIFEST)
    installer = load_verified('verified_guard_installer', GUARD_KIT / 'install_test_guard.py', guard_files.get('install_test_guard.py'))
    guard_unit = 'planner-rehearsal-guard-' + stamp + '.service'
    unit_file = Path('/etc/systemd/system') / guard_unit
    if unit_file.is_symlink() or not unit_file.is_file() or unit_file.stat().st_uid != 0 or unit_file.stat().st_mode & 0o022:
        fail('The reboot-guard unit is missing or unsafe.')
    if unit_file.read_text() != installer.guard_unit(GUARD_KIT, GUARD_MANIFEST, stamp):
        fail('The reboot-guard unit changed.')
    if show(guard_unit, 'FragmentPath') != str(unit_file) or show(guard_unit, 'DropInPaths') or show(guard_unit, 'Result') != 'success':
        fail('The loaded reboot guard is not the verified unit.')
    if subprocess.run(['/usr/bin/systemctl', 'is-enabled', '--quiet', guard_unit], timeout=20).returncode:
        fail('The reboot guard is not enabled.')
    for name, _ in guard.service_names(stamp):
        if show(name, 'LoadState') != 'not-found':
            fail('A rehearsal application service name is already in use.')
    timer_base = 'planner-rehearsal-probe-expire-' + stamp
    if show(timer_base + '.timer', 'LoadState') != 'not-found' or show(timer_base + '.service', 'LoadState') != 'not-found':
        fail('The rehearsal probe timer name is already in use.')
    directory = Path('/opt/planner-login-rehearsals') / stamp
    for path in (directory.parent, directory):
        if path.is_symlink() or not path.is_dir() or path.stat().st_uid != 0 or path.stat().st_mode & 0o077:
            fail('The private rehearsal directory is unsafe.')
    credential_path = directory / 'credentials.private.json'
    identity_path = directory / 'guard-identities.json'
    guard.private_file(credential_path); guard.private_file(identity_path)
    credentials = json.loads(credential_path.read_text()); pins = json.loads(identity_path.read_text())
    if set(credentials) != {'webPassword', 'apiPassword'} or not all(
            isinstance(v, str) and re.fullmatch(r'[A-Za-z0-9_-]{32,80}Aa1!', v) for v in credentials.values()):
        fail('The private rehearsal credentials are invalid.')
    if set(pins) != {'webSidSha256', 'apiSidSha256'} or not all(
            isinstance(v, str) and re.fullmatch(r'[0-9a-f]{64}', v) for v in pins.values()):
        fail('The pinned rehearsal identities are invalid.')
    admin = Path('/etc/planner/administrator.json'); guard.private_file(admin)
    password = json.loads(admin.read_text())['saPassword']
    if not isinstance(password, str) or not password:
        fail('The administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    environment = {'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                   'PLANNER_ADMIN_CONNECTION': 'Server=tcp:localhost,1433;Database=master;User ID=sa;Password='
                       + quoted + ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20',
                   'PLANNER_REHEARSAL_WEB_PASSWORD': credentials['webPassword'],
                   'PLANNER_REHEARSAL_API_PASSWORD': credentials['apiPassword'],
                   'PLANNER_REHEARSAL_WEB_SID_SHA256': pins['webSidSha256'],
                   'PLANNER_REHEARSAL_API_SID_SHA256': pins['apiSidSha256']}
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    timer_scheduled = False
    probe_ok = False
    cleanup_ok = False
    try:
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                fail('The planner deployment lock is unsafe.')
            try:
                fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError:
                fail('A planner backup or maintenance task is running.')
            subprocess.run(['/usr/bin/systemd-run', '--unit=' + timer_base, '--on-active=2min',
                            '--property=Description=Planner isolated rehearsal probe expiry ' + stamp,
                            '/usr/bin/systemctl', 'start', guard_unit], check=True,
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
            timer_scheduled = True
            verify_timer(timer_base, guard_unit)
            print('Running the short SQL authentication probe under the expiry guard.', flush=True)
            result = subprocess.run(['/usr/bin/dotnet', str(kit / 'runtime/Planner.RehearsalSqlProbe.dll'),
                                     'Planner_Rehearsal_' + stamp + '_AppTest'], env=environment,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
            expected = ('Rehearsal SQL authentication and isolation passed; both logins are disabled again.\n'
                        'The app copy remains restricted; no app service was started.')
            probe_ok = result.returncode == 0 and result.stdout.decode('utf-8', errors='replace').strip() == expected
    finally:
        if timer_scheduled:
            try:
                cleanup = subprocess.run(['/usr/bin/systemctl', 'start', guard_unit],
                                         stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=180)
                cleanup_ok = cleanup.returncode == 0 and show(guard_unit, 'Result') == 'success'
            except (OSError, ValueError, subprocess.SubprocessError):
                cleanup_ok = False
    if not probe_ok:
        fail('The SQL probe did not pass; the guard was invoked and the expiry timer remains in place.')
    if not cleanup_ok:
        fail('The SQL probe passed but guard confirmation needs attention; the expiry timer remains in place.')
    print('SQL authentication and copy isolation passed; both test logins are disabled again.')
    print('The reboot guard confirmed shutdown; no app service or public route was started.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The SQL probe did not complete; retain all files and investigate.', file=sys.stderr)
        sys.exit(1)
