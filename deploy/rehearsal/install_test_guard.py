#!/usr/bin/env python3
"""Install a retained reboot guard for two disabled, copy-only rehearsal logins."""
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
EXPECTED_KIT = Path('/opt/planner-login-guard-20261208-v1/unpacked/planner-login-guard-20261208-v1')
UNIT_DIRECTORY = Path('/etc/systemd/system')
LOGIN_BASE = Path('/opt/planner-login-rehearsals')


def fail(message):
    raise ValueError(message)


def private_file(path):
    if path.is_symlink() or not path.is_file():
        fail('A protected file is missing or linked.')
    info = path.stat()
    if info.st_uid != 0 or info.st_mode & 0o077:
        fail('A protected file has unexpected ownership or permissions.')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def guard_unit(kit, manifest_hash, stamp):
    if (kit != EXPECTED_KIT or not re.fullmatch(r'[0-9a-f]{64}', manifest_hash)
            or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', stamp)):
        fail('The guard kit, manifest or rehearsal timestamp is invalid.')
    return f'''[Unit]
Description=Planner isolated rehearsal guard {stamp}
After=mssql-server.service
Wants=mssql-server.service
StartLimitIntervalSec=0

[Service]
Type=oneshot
ExecStart=/usr/bin/python3 {kit / 'stop_test_services.py'} {manifest_hash} {stamp}
Restart=on-failure
RestartSec=20
TimeoutStartSec=420
NoNewPrivileges=yes

[Install]
WantedBy=multi-user.target
'''


def write_new(path, content, mode):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, mode)
    with os.fdopen(fd, 'w', encoding='utf-8', newline='\n') as stream:
        stream.write(content)
    os.chmod(path, mode)


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed installer as root on Ubuntu.')
    if len(sys.argv) != 3:
        fail('Supply the verified guard manifest and rehearsal timestamp.')
    manifest_hash, stamp = sys.argv[1:]
    kit = Path(__file__).absolute().parent
    unit_text = guard_unit(kit, manifest_hash, stamp)
    for directory in (kit, *kit.parents):
        if directory.is_symlink() or not directory.is_dir():
            fail('A guard kit directory is missing or linked.')
        info = directory.stat()
        if info.st_uid != 0 or info.st_mode & 0o022:
            fail('A guard kit directory has unexpected ownership or permissions.')
    if kit.stat().st_mode & 0o077:
        fail('The guard kit is not private.')
    manifest_path = kit / 'manifest.json'
    private_file(manifest_path)
    if digest(manifest_path) != manifest_hash:
        fail('The guard manifest changed.')
    manifest = json.loads(manifest_path.read_text())
    expected = manifest.get('files', {}).get('stop_test_services.py')
    stop_script = kit / 'stop_test_services.py'
    if not isinstance(expected, str) or stop_script.is_symlink() or not stop_script.is_file() or digest(stop_script) != expected:
        fail('The shutdown guard script changed.')
    spec = importlib.util.spec_from_file_location('verified_stop_guard', stop_script)
    guard = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(guard)
    guard.verify_kit(kit, manifest_hash)
    guard.service_names(stamp)

    directory = LOGIN_BASE / stamp
    for path in (LOGIN_BASE, directory, UNIT_DIRECTORY):
        if path.is_symlink() or not path.is_dir() or path.stat().st_uid != 0 or path.stat().st_mode & 0o022:
            fail('A required directory is unsafe.')
        for ancestor in path.parents:
            if ancestor.is_symlink() or not ancestor.is_dir() or ancestor.stat().st_uid != 0 or ancestor.stat().st_mode & 0o022:
                fail('A required directory ancestor is unsafe.')
    if directory.stat().st_mode & 0o077:
        fail('The rehearsal credential directory is not private.')
    credentials = directory / 'credentials.private.json'
    private_file(credentials)
    pin_path = directory / 'guard-identities.json'
    unit = UNIT_DIRECTORY / ('planner-rehearsal-guard-' + stamp + '.service')
    enabled_link = UNIT_DIRECTORY / 'multi-user.target.wants' / unit.name
    if any(os.path.lexists(path) for path in (pin_path, unit, enabled_link)):
        fail('A guard identity, unit or enablement link already exists.')
    for name in [unit.name, *(name for name, _ in guard.service_names(stamp))]:
        result = subprocess.run(['/usr/bin/systemctl', 'show', name, '-p', 'LoadState', '--value'],
                                stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
        if result.stdout.strip() != 'not-found':
            fail('A rehearsal service or guard name is already in use.')

    admin = Path('/etc/planner/administrator.json')
    private_file(admin)
    password = json.loads(admin.read_text())['saPassword']
    if not isinstance(password, str) or not password:
        fail('The administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    environment = {'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8',
                   'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                   'PLANNER_ADMIN_CONNECTION': 'Server=tcp:localhost,1433;Database=master;User ID=sa;Password='
                       + quoted + ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20'}
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        try:
            result = subprocess.run(['/usr/bin/dotnet', str(kit / 'runtime/Planner.RehearsalLoginGuard.dll'),
                                     'pin', 'Planner_Rehearsal_' + stamp + '_AppTest'], env=environment,
                                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=120)
        except (OSError, subprocess.TimeoutExpired):
            fail('The disabled-login identity check did not complete.')
        if result.returncode:
            fail('The disabled-login identity check did not pass.')
        pins = json.loads(result.stdout.decode('utf-8'))
        if set(pins) != {'webSidSha256', 'apiSidSha256'} or not all(
                isinstance(value, str) and re.fullmatch(r'[0-9a-f]{64}', value) for value in pins.values()):
            fail('The login identity check returned invalid data.')
        write_new(pin_path, json.dumps(pins), 0o600)
        write_new(unit, unit_text, 0o644)
        subprocess.run(['/usr/bin/systemctl', 'daemon-reload'], check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
        fragment = subprocess.run(['/usr/bin/systemctl', 'show', unit.name, '-p', 'FragmentPath', '--value'],
                                  check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
        dropins = subprocess.run(['/usr/bin/systemctl', 'show', unit.name, '-p', 'DropInPaths', '--value'],
                                 check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
        if fragment.stdout.strip() != str(unit) or dropins.stdout.strip():
            fail('The loaded guard unit has an unexpected fragment or override.')
        subprocess.run(['/usr/bin/systemctl', 'enable', unit.name], check=True,
                       stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
    # Release the lock before starting the guard, which acquires the same lock itself.
    subprocess.run(['/usr/bin/systemctl', 'start', unit.name], check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=480)
    if subprocess.run(['/usr/bin/systemctl', 'is-enabled', '--quiet', unit.name], timeout=20).returncode:
        fail('The reboot guard is not enabled.')
    print('The reboot guard is installed, enabled and has verified both test logins are disabled.')
    print('No rehearsal app or public route was started; all guard files are retained.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'Guard installation did not complete; retain all files and investigate.', file=sys.stderr)
        sys.exit(1)
