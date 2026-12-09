#!/usr/bin/env python3
"""Start a short loopback-only browser rehearsal under expiry and reboot guards."""
import fcntl
import json
import os
import platform
import re
import secrets
import socket
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
KIT = Path('/opt/planner-browser-rehearsal-20261208-v1/unpacked/planner-browser-rehearsal-20261208-v1')
SETTINGS_KIT = Path('/opt/planner-login-settings-20261208-v1/unpacked/planner-login-settings-20261208-v1')
SETTINGS_HASH = '9ca11b216f574e0bb797669d2d1bbccf83987ce761fc1a264f2e4cdf71c3dad6'
GUARD_KIT = Path('/opt/planner-login-guard-20261208-v1/unpacked/planner-login-guard-20261208-v1')
GUARD_HASH = '8a44705521933a4e4dd7f0cbe63991a4a214b156ded26d5a34a83dcf6e129236'
HELPER_KIT = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1')
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'


def fail(message):
    raise ValueError(message)


def show(unit, prop):
    result = subprocess.run(['/usr/bin/systemctl', 'show', unit, '-p', prop, '--value'],
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
    if result.returncode and result.stdout.strip() != 'not-found':
        fail('A systemd unit could not be inspected.')
    return result.stdout.strip()


def verify_timer(base, guard, inspect=show):
    timer, service = base + '.timer', base + '.service'
    expected_exec = '{ path=/usr/bin/systemctl ; argv[]=/usr/bin/systemctl start ' + guard + ' ;'
    if (inspect(timer, 'ActiveState') != 'active' or inspect(timer, 'Triggers') != service or
            'OnActiveUSec=15min' not in inspect(timer, 'TimersMonotonic') or
            inspect(service, 'Transient') != 'yes' or inspect(service, 'DropInPaths') or
            inspect(service, 'FragmentPath') != '/run/systemd/transient/' + service or
            not inspect(service, 'ExecStart').startswith(expected_exec)):
        fail('The rehearsal expiry timer did not match the expected guard action.')


def validate_retained_key(name, is_link, is_file, owner, group, mode, permitted_owners, expected_group):
    if (is_link or not is_file or not re.fullmatch(r'key-[0-9a-f-]+\.xml', name)
            or owner not in permitted_owners or group != expected_group or mode & 0o037):
        fail('A retained rehearsal key has unexpected ownership or permissions.')


def ensure_no_prior_timers(stamp, runner=subprocess.run):
    if not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', stamp):
        fail('The rehearsal timestamp is invalid.')
    result = runner(['/usr/bin/systemctl', 'list-units', '--type=timer', '--state=active',
                     '--no-legend', '--plain', 'planner-rehearsal-app-expire-' + stamp + '-*.timer'],
                    stdout=subprocess.PIPE, stderr=subprocess.PIPE, text=True, timeout=20)
    if result.returncode or result.stdout.strip():
        fail('A previous rehearsal expiry timer is still active.')


def service_command(stamp, part, credential_path, executable):
    if not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', stamp) or part not in ('web', 'api', 'proxy'):
        fail('The rehearsal service name is invalid.')
    name = 'planner-rehearsal-' + part + '-' + stamp
    user = 'planner-api' if part == 'api' else 'planner-web'
    release = '/opt/planner-demo/releases/planner-demo-feedback-20261207-review4'
    working = release + '/' + (part if part != 'proxy' else 'web')
    return ['/usr/bin/systemd-run', '--quiet', '--unit=' + name,
            '--property=Description=Planner isolated rehearsal ' + part + ' ' + stamp,
            '--property=Type=exec', '--property=User=' + user, '--property=Group=' + user,
            '--property=SupplementaryGroups=planner-keys', '--property=UMask=0027',
            '--property=NoNewPrivileges=yes', '--property=WorkingDirectory=' + working,
            '--property=LoadCredential=config:' + str(credential_path), *executable]


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def smoke_health():
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    with opener.open('https://localhost:59291/health/live', timeout=3) as response:
        if response.status != 200 or response.read(1024) != b'Healthy':
            fail('The isolated API health check failed.')
    with opener.open('http://localhost:59292/Account/Login', timeout=3) as response:
        page = response.read(200_000)
        if response.status != 200 or b'name="Password"' not in page or b'Try demo' not in page:
            fail('The isolated login page check failed.')


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run the reviewed smoke test as root on Ubuntu.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified smoke-test manifest and rehearsal timestamp.')
    manifest_hash, stamp = sys.argv[1:]
    kit = Path(__file__).absolute().parent
    if kit != KIT:
        fail('The smoke-test kit path is unexpected.')
    for base in (kit, SETTINGS_KIT, GUARD_KIT, HELPER_KIT):
        for directory in (base, *base.parents):
            if directory.is_symlink() or not directory.is_dir() or directory.stat().st_uid != 0 or directory.stat().st_mode & 0o022:
                fail('A reviewed rehearsal directory is missing or unsafe.')
    # Bootstrap the integrity checker only from its pinned root-owned file.
    import hashlib
    import importlib.util
    def load(name, path, expected):
        if path.is_symlink() or not path.is_file():
            fail('A reviewed helper is missing or linked.')
        with path.open('rb') as stream:
            if hashlib.file_digest(stream, 'sha256').hexdigest() != expected:
                fail('A reviewed helper changed.')
        spec = importlib.util.spec_from_file_location(name, path)
        module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
        return module
    helper = load('smoke_copy_helper', HELPER_KIT / 'prepare_app_copy.py', HELPER_HASH)
    helper.verify_kit(kit, manifest_hash, {'start_browser_rehearsal.py', 'runtime/Planner.RehearsalEnable.dll',
                                           'runtime/Planner.RehearsalEnable.deps.json',
                                           'runtime/Planner.RehearsalEnable.runtimeconfig.json'})
    settings_manifest = helper.verify_kit(SETTINGS_KIT, SETTINGS_HASH, {'prepare_login_settings.py', 'login_config.py',
        'runtime/Planner.RehearsalConfigCheck.dll'})
    preparer = load('smoke_settings', SETTINGS_KIT / 'prepare_login_settings.py', settings_manifest['files']['prepare_login_settings.py'])
    config = load('smoke_config', SETTINGS_KIT / 'login_config.py', settings_manifest['files']['login_config.py'])
    guard_manifest_file = GUARD_KIT / 'manifest.json'
    if guard_manifest_file.is_symlink() or not guard_manifest_file.is_file():
        fail('The rehearsal guard manifest is missing or linked.')
    guard_manifest_bytes = guard_manifest_file.read_bytes()
    if hashlib.sha256(guard_manifest_bytes).hexdigest() != GUARD_HASH:
        fail('The rehearsal guard manifest changed.')
    guard_manifest = json.loads(guard_manifest_bytes)
    guard = load('smoke_guard', GUARD_KIT / 'stop_test_services.py', guard_manifest['files']['stop_test_services.py'])
    guard.verify_kit(GUARD_KIT, GUARD_HASH)
    installer = load('smoke_guard_installer', GUARD_KIT / 'install_test_guard.py', guard_manifest['files']['install_test_guard.py'])
    guard_unit = 'planner-rehearsal-guard-' + stamp + '.service'
    unit_file = Path('/etc/systemd/system') / guard_unit
    if (unit_file.is_symlink() or not unit_file.is_file() or unit_file.stat().st_uid != 0 or unit_file.stat().st_mode & 0o022 or
            unit_file.read_text() != installer.guard_unit(GUARD_KIT, GUARD_HASH, stamp) or
            show(guard_unit, 'FragmentPath') != str(unit_file) or show(guard_unit, 'DropInPaths') or
            show(guard_unit, 'Result') != 'success' or
            subprocess.run(['/usr/bin/systemctl', 'is-enabled', '--quiet', guard_unit], timeout=20).returncode):
        fail('The verified rehearsal guard is not ready.')
    preparer.verify_release()
    current = Path('/opt/planner-demo/current')
    if not current.is_symlink() or current.resolve() != preparer.RELEASE:
        fail('The protected demo release changed.')
    directory = Path('/opt/planner-login-rehearsals') / stamp
    preparer.root_directory(directory.parent, private=True); preparer.root_directory(directory, private=True)
    credentials = preparer.private_json(directory / 'credentials.private.json')
    pins = preparer.private_json(directory / 'guard-identities.json')
    if set(credentials) != {'webPassword', 'apiPassword'} or not all(
            isinstance(v, str) and re.fullmatch(r'[A-Za-z0-9_-]{32,80}Aa1!', v) for v in credentials.values()):
        fail('The protected rehearsal credentials are invalid.')
    if set(pins) != {'webSidSha256', 'apiSidSha256'} or not all(
            isinstance(v, str) and re.fullmatch(r'[0-9a-f]{64}', v) for v in pins.values()):
        fail('The pinned rehearsal identities are invalid.')
    database = 'Planner_Rehearsal_' + stamp + '_AppTest'
    expected_web, expected_api = config.build_login_settings(database, credentials['webPassword'], credentials['apiPassword'])
    for part, expected in (('web', expected_web), ('api', expected_api)):
        settings = preparer.private_json(directory / (part + '.private.json'))
        if settings != expected:
            fail('The protected rehearsal configuration changed.')
        preparer.validate_config(SETTINGS_KIT, database, part, settings)
    shared = Path('/opt/planner-rehearsal-shared')
    import grp
    gid = grp.getgrnam('planner-keys').gr_gid
    for path, mode in ((shared, 0o750), (shared / stamp, 0o750), (shared / stamp / 'keys', 0o2770)):
        if path.is_symlink() or not path.is_dir() or path.stat().st_uid != 0 or path.stat().st_gid != gid or stat.S_IMODE(path.stat().st_mode) != mode:
            fail('The separate rehearsal key directory is unsafe.')
    import pwd
    permitted_owners = {pwd.getpwnam('planner-web').pw_uid, pwd.getpwnam('planner-api').pw_uid}
    for key in (shared / stamp / 'keys').iterdir():
        info = key.lstat()
        validate_retained_key(key.name, key.is_symlink(), stat.S_ISREG(info.st_mode), info.st_uid,
                              info.st_gid, info.st_mode, permitted_owners, gid)
    for service in ('mssql-server', 'planner-api', 'planner-web', 'planner-demo-api', 'planner-demo-web', 'caddy'):
        if subprocess.run(['/usr/bin/systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            fail('A required Planner service is not active.')
    for name, _ in guard.service_names(stamp):
        if show(name, 'LoadState') != 'not-found':
            fail('A rehearsal app service name is already in use.')
    ensure_no_prior_timers(stamp)
    for port in (59291, 59292, 59293):
        with socket.socket() as port_check:
            try: port_check.bind(('127.0.0.1', port))
            except OSError: fail('A rehearsal loopback port is already in use.')
    admin = preparer.private_json(Path('/etc/planner/administrator.json'))
    password = admin['saPassword']
    if not isinstance(password, str) or not password: fail('The administrator configuration is invalid.')
    quoted = '"' + password.replace('"', '""') + '"'
    nonce = secrets.token_hex(6)
    timer_base = 'planner-rehearsal-app-expire-' + stamp + '-' + nonce
    proxy_file = directory / ('proxy-' + nonce + '.private.caddy')
    environment = {'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                   'PLANNER_ADMIN_CONNECTION': 'Server=tcp:localhost,1433;Database=master;User ID=sa;Password=' + quoted +
                       ';Encrypt=True;TrustServerCertificate=False;Connect Timeout=20',
                   'PLANNER_REHEARSAL_WEB_SID_SHA256': pins['webSidSha256'],
                   'PLANNER_REHEARSAL_API_SID_SHA256': pins['apiSidSha256'],
                   'PLANNER_REHEARSAL_TIMER': timer_base + '.timer'}
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    scheduled = False; smoke_ok = False; keep_running = False; cleanup_ok = False
    try:
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                fail('The planner deployment lock is unsafe.')
            try: fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
            except BlockingIOError: fail('A planner backup or maintenance task is running.')
            preparer.create_new(proxy_file, config.loopback_proxy_config())
            validated = subprocess.run(['/usr/bin/caddy', 'validate', '--config', str(proxy_file), '--adapter', 'caddyfile'],
                                       env={'PATH': '/usr/bin:/bin', 'HOME': '/root'},
                                       stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=20)
            if validated.returncode:
                fail('The loopback proxy configuration did not validate.')
            subprocess.run(['/usr/bin/systemd-run', '--unit=' + timer_base, '--on-active=15min',
                            '--property=Description=Planner isolated browser rehearsal expiry ' + stamp,
                            '/usr/bin/systemctl', 'start', guard_unit], check=True,
                           stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
            scheduled = True
            verify_timer(timer_base, guard_unit)
            print('Starting the loopback-only browser rehearsal under the expiry guard.', flush=True)
            enabled = subprocess.run(['/usr/bin/dotnet', str(kit / 'runtime/Planner.RehearsalEnable.dll'), database],
                                     env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
            if enabled.returncode or enabled.stdout.strip() != b'Pinned copy-only rehearsal logins enabled under the expiry guard.':
                fail('The copy-only rehearsal logins could not be enabled.')
            for part in ('api', 'web', 'proxy'):
                if show(timer_base + '.timer', 'ActiveState') != 'active':
                    fail('The rehearsal expiry timer ended during startup.')
                if part == 'proxy':
                    credential = proxy_file
                    credential_path = '/run/credentials/planner-rehearsal-proxy-' + stamp + '.service/config'
                    executable = ['/usr/bin/env', '-i', 'PATH=/usr/bin:/bin', 'HOME=/', '/usr/bin/caddy',
                                  'run', '--config', credential_path, '--adapter', 'caddyfile']
                else:
                    credential = directory / (part + '.private.json')
                    executable = config.application_command(database, part)
                subprocess.run(service_command(stamp, part, credential, executable), check=True,
                               stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
            deadline = time.monotonic() + 45
            while time.monotonic() < deadline:
                if show(timer_base + '.timer', 'ActiveState') != 'active':
                    fail('The rehearsal expiry timer ended during startup.')
                try:
                    smoke_health()
                    if not all(subprocess.run(['/usr/bin/systemctl', 'is-active', '--quiet', unit], timeout=10).returncode == 0
                               for unit, _ in guard.service_names(stamp)):
                        fail('A rehearsal service stopped during the smoke test.')
                    smoke_ok = True
                    break
                except (OSError, urllib.error.URLError):
                    time.sleep(1)
            if not smoke_ok:
                fail('The isolated browser rehearsal did not pass its startup checks.')
            if show(timer_base + '.timer', 'ActiveState') != 'active':
                fail('The rehearsal expiry timer ended during startup.')
            keep_running = True
    finally:
        if scheduled and not keep_running:
            try:
                result = subprocess.run(['/usr/bin/systemctl', 'start', guard_unit],
                                        stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=180)
                cleanup_ok = result.returncode == 0 and show(guard_unit, 'Result') == 'success'
            except (OSError, ValueError, subprocess.SubprocessError):
                cleanup_ok = False
    if not keep_running:
        if not cleanup_ok: fail('Rehearsal shutdown confirmation needs attention.')
        fail('The isolated browser rehearsal did not start; the guard was invoked.')
    print('The isolated login page and API are ready on the loopback-only rehearsal.')
    print('The guard will stop the rehearsal automatically 15 minutes after its timer started.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The rehearsal did not complete; retain all files and investigate.', file=sys.stderr)
        sys.exit(1)
