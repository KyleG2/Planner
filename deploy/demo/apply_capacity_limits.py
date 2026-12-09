#!/usr/bin/env python3
"""Apply the tested storage limits only to the disposable demo database."""
import fcntl
import hashlib
import importlib.util
import os
import shutil
import stat
import subprocess
import sys
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
KIT = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1')
DEPS = Path('/opt/planner-copy-compare-20261208-v1/unpacked/planner-copy-compare-20261208-v1')
SOURCE = Path('/home/ubuntu/planner-demo-capacity-limit-20261208-v1.dll')
RECORD = Path('/opt/planner-demo-capacity-limit-20261208-v1')
MANIFEST_HASH = 'f7c80ceb3c65d5b207f5a6da54853518be7b53a48bea595cef43cee446816955'
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'
TOOL_HASH = '97a6e0a8c878defe318f1da55594e5093cc8d18ae17316e695e6af557da7b8b9'


def digest(path):
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    if os.geteuid() != 0 or os.path.lexists(RECORD):
        raise ValueError('Run once as root with a new record path.')
    if Path('/opt/planner-demo/current').resolve() != Path('/opt/planner-demo/releases/planner-demo-traffic-20261208-review1'):
        raise ValueError('The live demo release changed.')
    for base in (KIT, DEPS):
        for path in (base, *base.parents):
            info = path.lstat()
            if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('A required dependency directory is unsafe.')
    helper_path = KIT / 'prepare_app_copy.py'
    if helper_path.is_symlink() or digest(helper_path) != HELPER_HASH or digest(KIT / 'manifest.json') != MANIFEST_HASH:
        raise ValueError('The verified dependency helper changed.')
    spec = importlib.util.spec_from_file_location('verified_demo_storage_helper', helper_path)
    helper = importlib.util.module_from_spec(spec); spec.loader.exec_module(helper)
    helper.verify_kit(KIT, MANIFEST_HASH, {'prepare_app_copy.py', 'appcopy/Planner.RehearsalAppCopy.dll'})
    helper.verify_kit(DEPS, helper.DEPENDENCY_MANIFEST, {'compare/Planner.RehearsalCompare.dll',
        'compare/Planner.RehearsalCompare.deps.json', 'compare/Planner.RehearsalCompare.runtimeconfig.json'})
    if SOURCE.is_symlink() or not SOURCE.is_file():
        raise ValueError('The demo limit tool is missing.')
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            raise ValueError('A required service is not active.')
    environment = helper.administrator_environment()
    for key in list(environment):
        if key.upper().startswith(('DOTNET_', 'COMPLUS_', 'COREHOST_', 'LD_')): environment.pop(key)
    environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    os.umask(0o077); RECORD.mkdir(mode=0o700)
    uploaded = RECORD / 'uploaded.dll'
    with SOURCE.open('rb') as source, uploaded.open('xb') as output: shutil.copyfileobj(source, output)
    if digest(uploaded) != TOOL_HASH:
        raise ValueError('The tested demo limit tool changed.')
    shutil.copytree(DEPS / 'compare', RECORD / 'compare')
    tool = RECORD / 'compare/Planner.DemoCapacity.dll'
    with uploaded.open('rb') as source, tool.open('xb') as output: shutil.copyfileobj(source, output)
    command = ['/usr/bin/dotnet', 'exec', '--depsfile', str(RECORD / 'compare/Planner.RehearsalCompare.deps.json'),
        '--runtimeconfig', str(RECORD / 'compare/Planner.RehearsalCompare.runtimeconfig.json'), str(tool), 'apply']
    result = subprocess.run(command, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=120)
    expected = ('Demo storage is capped at 512 MiB data and 256 MiB log with SIMPLE recovery.\n'
                'Previous storage settings were retained; the personal database was not changed.')
    if result.returncode or result.stdout.decode('utf8', errors='replace').strip() != expected:
        raise ValueError('Demo storage limits did not complete; inspect the retained pre-change record before retrying.')
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    request = urllib.request.Request('http://127.0.0.1:5081/Demo', headers={
        'Host': 'demo.kylesplanner.co.uk', 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': '192.0.2.220'})
    with opener.open(request, timeout=10) as response:
        if response.status != 200 or b'Try Planner' not in response.read(1024 * 1024):
            raise ValueError('The demo landing check failed after the storage change.')
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            raise ValueError('A service needs inspection after the storage change.')
    print(expected)
    print('The demo and personal app services remain healthy.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'The demo storage change did not complete; inspect the retained record.')
        raise SystemExit(1)
