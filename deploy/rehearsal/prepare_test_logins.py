#!/usr/bin/env python3
"""Create disabled, copy-only SQL logins; never enable them or start services."""
import fcntl
import hashlib
import importlib.util
import json
import os
import platform
import re
import secrets
import shutil
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'
LOGIN_BASE = Path('/opt/planner-login-rehearsals')


def fail(message):
    raise ValueError(message)


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def private_directory(path, owner):
    if path.is_symlink() or not path.is_dir():
        fail('A private directory is missing or linked.')
    info = path.stat()
    if info.st_uid != owner or info.st_mode & 0o077:
        fail('A private directory has unexpected ownership or permissions.')


def create_credentials(directory, owner=0):
    private_directory(directory, owner)
    path = directory / 'credentials.private.json'
    web = secrets.token_urlsafe(36) + 'Aa1!'
    api = secrets.token_urlsafe(36) + 'Aa1!'
    if web == api:
        fail('Unable to generate separate rehearsal credentials.')
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w', encoding='utf-8') as stream:
        json.dump({'webPassword': web, 'apiPassword': api}, stream)
    info = path.stat()
    if info.st_uid != owner or info.st_mode & 0o077:
        fail('The rehearsal credential file has unexpected permissions.')
    return web, api


def main():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        fail('Run this reviewed tool as root on the Ubuntu server.')
    if len(sys.argv) != 3 or not re.fullmatch(r'[0-9a-f]{64}', sys.argv[1]) or not re.fullmatch(r'20[0-9]{6}_[0-9]{6}', sys.argv[2]):
        fail('Supply the verified manifest SHA-256 and rehearsal timestamp.')
    kit = Path(__file__).absolute().parent
    for directory in (kit, *kit.parents):
        if directory.is_symlink() or not directory.is_dir():
            fail('A rehearsal kit directory is missing or linked.')
        info = directory.stat()
        if info.st_uid != 0 or info.st_mode & 0o022:
            fail('A rehearsal kit directory has unexpected permissions.')
    private_directory(kit, 0)
    helper_path = kit / 'prepare_app_copy.py'
    if helper_path.is_symlink() or not helper_path.is_file() or digest(helper_path) != HELPER_HASH:
        fail('The reviewed server helper is missing or changed.')
    spec = importlib.util.spec_from_file_location('verified_app_copy_helper', helper_path)
    helper = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(helper)
    required = {'prepare_test_logins.py', 'prepare_app_copy.py',
                'tools/Planner.RehearsalAppAudit.dll', 'tools/Planner.RehearsalTestLogins.dll'}
    manifest = helper.verify_kit(kit, sys.argv[1], required)
    dependencies = helper.DEPENDENCIES
    for directory in (dependencies, *dependencies.parents):
        helper.check_directory(directory, 0)
    helper.verify_kit(dependencies, helper.DEPENDENCY_MANIFEST, {
        'compare/Planner.RehearsalCompare.dll', 'compare/Planner.RehearsalCompare.deps.json',
        'compare/Planner.RehearsalCompare.runtimeconfig.json',
    })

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
        helper.check_directory(Path('/opt'), 0)
        if os.path.lexists(LOGIN_BASE):
            private_directory(LOGIN_BASE, 0)
        else:
            LOGIN_BASE.mkdir(mode=0o700)
            private_directory(LOGIN_BASE, 0)
        directory = LOGIN_BASE / sys.argv[2]
        if os.path.lexists(directory):
            fail('The private login-rehearsal directory already exists.')
        directory.mkdir(mode=0o700)
        private_directory(directory, 0)
        shutil.copytree(dependencies / 'compare', directory / 'runtime')
        runtime = directory / 'runtime'
        for name in ('Planner.RehearsalAppAudit.dll', 'Planner.RehearsalTestLogins.dll'):
            source = kit / 'tools' / name
            target = runtime / name
            with source.open('rb') as incoming, target.open('xb') as outgoing:
                shutil.copyfileobj(incoming, outgoing)
            if digest(target) != manifest['files']['tools/' + name]:
                fail('A copied rehearsal tool changed.')
        environment = {'PATH': '/usr/bin:/bin', 'HOME': '/root', 'LANG': 'C.UTF-8',
                       'DOTNET_CLI_TELEMETRY_OPTOUT': '1',
                       'PLANNER_ADMIN_CONNECTION': helper.administrator_environment()['PLANNER_ADMIN_CONNECTION']}
        database = 'Planner_Rehearsal_' + sys.argv[2] + '_AppTest'
        common = ['/usr/bin/dotnet', 'exec', '--depsfile', str(runtime / 'Planner.RehearsalCompare.deps.json'),
                  '--runtimeconfig', str(runtime / 'Planner.RehearsalCompare.runtimeconfig.json')]
        print('Checking the restricted app copy before preparing disabled test logins.', flush=True)
        try:
            audit = subprocess.run(common + [str(runtime / 'Planner.RehearsalAppAudit.dll'), database],
                                   env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=120)
        except (OSError, subprocess.TimeoutExpired):
            fail('The app-copy audit did not complete; no test logins were created.')
        expected_audit = ('Application-copy access prerequisites passed the read-only metadata audit.\n'
                          'The copy remains restricted; no access, account or data was changed.')
        if audit.returncode or audit.stdout.decode('utf-8', errors='replace').strip() != expected_audit:
            fail('The app-copy audit did not pass; no test logins were created.')
        web, api = create_credentials(directory)
        environment['PLANNER_REHEARSAL_WEB_PASSWORD'] = web
        environment['PLANNER_REHEARSAL_API_PASSWORD'] = api
        try:
            result = subprocess.run(common + [str(runtime / 'Planner.RehearsalTestLogins.dll'), database],
                                    env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=300)
        except (OSError, subprocess.TimeoutExpired):
            fail('The login preparation did not complete; retain all files and any disabled logins.')
        expected = ('Two disabled rehearsal SQL logins were created and retained.\n'
                    'They can access the restricted app copy and no other user database.\n'
                    'The live planner was not changed; no app service was started.')
        if result.returncode or result.stdout.decode('utf-8', errors='replace').strip() != expected:
            fail('The login preparation did not pass; retain all files and any disabled logins.')
        print(expected)
        print('The separate app copy remains restricted; credentials are stored privately on the VPS.')


if __name__ == '__main__':
    try:
        os.umask(0o077)
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError, subprocess.SubprocessError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'The login preparation did not complete; retain all files and any disabled logins.', file=sys.stderr)
        sys.exit(1)
