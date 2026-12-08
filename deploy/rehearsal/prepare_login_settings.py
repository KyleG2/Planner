#!/usr/bin/env python3
"""Prepare protected settings for a separate app rehearsal; start nothing."""
import fcntl
import grp
import hashlib
import importlib.util
import json
import os
import platform
import pwd
import re
import socket
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
KIT = Path('/opt/planner-login-settings-20261208-v1/unpacked/planner-login-settings-20261208-v1')
HELPER = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1/prepare_app_copy.py')
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'
RELEASE = Path('/opt/planner-demo/releases/planner-demo-feedback-20261207-review4')
RELEASE_MANIFEST_HASH = 'b3acd117dbbb3d30aa36cfaf379816f56acf6333ed20d57e2459ddef52c65946'
SCHEMA = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'


def fail(message):
    raise ValueError(message)


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def checked_module(name, path, expected):
    if path.is_symlink() or not path.is_file() or digest(path) != expected:
        fail('A reviewed helper is missing or changed.')
    spec = importlib.util.spec_from_file_location(name, path)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def root_directory(path, private=False):
    if path.is_symlink() or not path.is_dir():
        fail('A required directory is missing or linked.')
    info = path.stat()
    if info.st_uid != 0 or info.st_mode & (0o077 if private else 0o022):
        fail('A required directory has unsafe permissions.')


def verify_release():
    for path in (RELEASE, *RELEASE.parents):
        root_directory(path)
    manifest_path = RELEASE / 'release.json'
    if manifest_path.is_symlink() or not manifest_path.is_file() or digest(manifest_path) != RELEASE_MANIFEST_HASH:
        fail('The reviewed demo release manifest changed.')
    manifest = json.loads(manifest_path.read_text())
    if manifest.get('schema') != SCHEMA:
        fail('The reviewed demo release schema changed.')
    actual = {}
    for path in RELEASE.rglob('*'):
        if path.is_symlink():
            fail('The reviewed release contains a symbolic link.')
        info = path.stat()
        if info.st_uid != 0 or info.st_mode & 0o022 or not (path.is_file() or path.is_dir()):
            fail('The reviewed release has unsafe permissions or file types.')
        if path.is_file() and path != manifest_path:
            actual[path.relative_to(RELEASE).as_posix()] = digest(path)
    if actual != manifest.get('files'):
        fail('The reviewed release files changed.')


def private_json(path):
    if path.is_symlink() or not path.is_file():
        fail('A private rehearsal file is missing or linked.')
    info = path.stat()
    if info.st_uid != 0 or info.st_mode & 0o077:
        fail('A private rehearsal file has unsafe permissions.')
    return json.loads(path.read_text())


def create_new(path, content):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w', encoding='utf-8') as stream:
        stream.write(content)


def validate_config(kit, database, part, settings):
    result = subprocess.run(['/usr/bin/dotnet', str(kit / 'runtime/Planner.RehearsalConfigCheck.dll'), part, database],
                            input=json.dumps(settings).encode(), stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                            env={'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8',
                                 'DOTNET_CLI_TELEMETRY_OPTOUT': '1'}, timeout=30)
    if result.returncode or result.stdout.strip() != b'Isolated rehearsal configuration passed validation.':
        fail('The private rehearsal configuration did not pass validation.')


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run the reviewed preparation tool as root on Ubuntu.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified kit manifest and rehearsal timestamp.')
    manifest_hash, stamp = sys.argv[1:]
    kit = Path(__file__).absolute().parent
    if kit != KIT:
        fail('The rehearsal kit path is unexpected.')
    for base in (kit, HELPER.parent):
        for path in (base, *base.parents):
            root_directory(path)
    helper = checked_module('verified_app_copy_helper', HELPER, HELPER_HASH)
    manifest = helper.verify_kit(kit, manifest_hash, {'prepare_login_settings.py', 'login_config.py',
        'runtime/Planner.RehearsalConfigCheck.dll', 'runtime/Planner.RehearsalConfigCheck.deps.json',
        'runtime/Planner.RehearsalConfigCheck.runtimeconfig.json'})
    config = checked_module('verified_login_config', kit / 'login_config.py', manifest['files']['login_config.py'])
    verify_release()
    current = Path('/opt/planner-demo/current')
    if not current.is_symlink() or current.resolve() != RELEASE:
        fail('The current protected demo release changed.')
    private = Path('/opt/planner-login-rehearsals') / stamp
    root_directory(private.parent, private=True)
    root_directory(private, private=True)
    credentials = private_json(private / 'credentials.private.json')
    if set(credentials) != {'webPassword', 'apiPassword'} or not all(
        isinstance(value, str) and re.fullmatch(r'[A-Za-z0-9_-]{32,80}Aa1!', value)
        for value in credentials.values()):
        fail('The protected rehearsal credentials are invalid.')
    private_json(private / 'guard-identities.json')
    group = grp.getgrnam('planner-keys').gr_gid
    for user in ('planner-web', 'planner-api'):
        entry = pwd.getpwnam(user)
        if group not in os.getgrouplist(user, entry.pw_gid):
            fail('A rehearsal service account cannot use the shared key group.')
    ubuntu = pwd.getpwnam('ubuntu')
    if group in os.getgrouplist('ubuntu', ubuntu.pw_gid):
        fail('The SSH account can access the shared key group.')
    for service in ('mssql-server', 'planner-api', 'planner-web', 'planner-demo-api', 'planner-demo-web', 'caddy'):
        if subprocess.run(['/usr/bin/systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            fail('A required service is not active.')
    guard = 'planner-rehearsal-guard-' + stamp + '.service'
    if subprocess.run(['/usr/bin/systemctl', 'is-enabled', '--quiet', guard], timeout=10).returncode:
        fail('The rehearsal shutdown guard is not enabled.')
    for part in ('web', 'api', 'proxy'):
        unit = 'planner-rehearsal-' + part + '-' + stamp + '.service'
        status = subprocess.run(['/usr/bin/systemctl', 'show', unit, '-p', 'LoadState', '--value'],
                                stdout=subprocess.PIPE, text=True, timeout=10)
        if status.stdout.strip() != 'not-found':
            fail('A rehearsal service name is already in use.')
    for user, path in [('planner-web', RELEASE / 'web/Planner App.dll'),
                       ('planner-api', RELEASE / 'api/Planner.Api.dll'),
                       ('planner-api', Path('/etc/planner/api-tls/server.crt')),
                       ('planner-api', Path('/etc/planner/api-tls/server.key')),
                       ('planner-web', Path('/etc/planner/login-keys/protection.key')),
                       ('planner-api', Path('/etc/planner/login-keys/protection.key'))]:
        if subprocess.run(['/usr/bin/sudo', '-n', '-u', user, 'test', '-r', str(path)], timeout=10).returncode:
            fail('A rehearsal service account cannot read a required application file.')
    for port in (59291, 59292, 59293):
        with socket.socket() as probe:
            try:
                probe.bind(('127.0.0.1', port))
            except OSError:
                fail('A required loopback rehearsal port is unavailable.')
    outputs = [private / 'web.private.json', private / 'api.private.json']
    shared = Path('/opt/planner-rehearsal-shared')
    if os.path.lexists(shared) or any(os.path.lexists(path) for path in outputs):
        fail('A rehearsal settings or key directory already exists.')
    database = 'Planner_Rehearsal_' + stamp + '_AppTest'
    web, api = config.build_login_settings(database, credentials['webPassword'], credentials['apiPassword'])
    validate_config(kit, database, 'web', web)
    validate_config(kit, database, 'api', api)
    fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as lock:
        info = os.fstat(lock.fileno())
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            fail('The planner deployment lock is unsafe.')
        try:
            fcntl.flock(lock, fcntl.LOCK_EX | fcntl.LOCK_NB)
        except BlockingIOError:
            fail('A planner backup or maintenance task is running.')
        create_new(outputs[0], json.dumps(web))
        create_new(outputs[1], json.dumps(api))
        shared.mkdir(mode=0o700)
        os.chown(shared, 0, group)
        shared.chmod(0o750)
        directory = shared / stamp
        directory.mkdir(mode=0o700)
        os.chown(directory, 0, group)
        directory.chmod(0o750)
        keys = directory / 'keys'
        keys.mkdir(mode=0o700)
        os.chown(keys, 0, group)
        keys.chmod(0o2770)
    print('Protected web and API settings and a separate shared test key directory are prepared.')
    print('No application service was started and no database or public route was changed.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'Preparation did not complete; retain any files and investigate.', file=sys.stderr)
        sys.exit(1)
