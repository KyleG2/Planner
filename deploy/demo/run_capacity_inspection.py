#!/usr/bin/env python3
"""Inspect only disposable-demo SQL storage using verified existing dependencies."""
import fcntl
import hashlib
import importlib.util
import os
import re
import shutil
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
KIT = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1')
DEPENDENCIES = Path('/opt/planner-copy-compare-20261208-v1/unpacked/planner-copy-compare-20261208-v1')
SOURCE = Path('/home/ubuntu/planner-demo-capacity-inspect-20261208-v1.dll')
RUNTIME = Path('/opt/planner-demo-capacity-inspect-20261208-v1')
MANIFEST_HASH = 'f7c80ceb3c65d5b207f5a6da54853518be7b53a48bea595cef43cee446816955'
HELPER_HASH = '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf'
TOOL_HASH = '6603b71e1a84cb420d0fc2d06cbbe07e28a5fd7370cddf0b0219314f1d051da4'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    if os.geteuid() != 0 or os.path.lexists(RUNTIME):
        raise ValueError('Run once as root with a new inspection directory.')
    for base in (KIT, DEPENDENCIES):
        for path in (base, *base.parents):
            info = path.lstat()
            if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('A required dependency directory is unsafe.')
    helper_file = KIT / 'prepare_app_copy.py'
    if (helper_file.is_symlink() or digest(helper_file) != HELPER_HASH or
            digest(KIT / 'manifest.json') != MANIFEST_HASH):
        raise ValueError('The verified dependency helper changed.')
    spec = importlib.util.spec_from_file_location('verified_demo_capacity_helper', helper_file)
    helper = importlib.util.module_from_spec(spec); spec.loader.exec_module(helper)
    helper.verify_kit(KIT, MANIFEST_HASH, {'prepare_app_copy.py', 'appcopy/Planner.RehearsalAppCopy.dll'})
    helper.verify_kit(DEPENDENCIES, helper.DEPENDENCY_MANIFEST, {
        'compare/Planner.RehearsalCompare.dll', 'compare/Planner.RehearsalCompare.deps.json',
        'compare/Planner.RehearsalCompare.runtimeconfig.json'})
    if SOURCE.is_symlink() or not SOURCE.is_file():
        raise ValueError('The demo inspection upload is missing.')
    environment = helper.administrator_environment()
    for key in list(environment):
        if key.upper().startswith(('DOTNET_', 'COMPLUS_', 'COREHOST_', 'LD_')):
            environment.pop(key)
    environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    os.umask(0o077); RUNTIME.mkdir(mode=0o700)
    uploaded = RUNTIME / 'uploaded.dll'
    with SOURCE.open('rb') as source, uploaded.open('xb') as target:
        shutil.copyfileobj(source, target)
    if digest(uploaded) != TOOL_HASH:
        raise ValueError('The demo inspection checksum does not match.')
    shutil.copytree(DEPENDENCIES / 'compare', RUNTIME / 'compare')
    tool = RUNTIME / 'compare/Planner.DemoCapacity.dll'
    with uploaded.open('rb') as source, tool.open('xb') as target:
        shutil.copyfileobj(source, target)
    command = ['/usr/bin/dotnet', 'exec', '--depsfile', str(RUNTIME / 'compare/Planner.RehearsalCompare.deps.json'),
               '--runtimeconfig', str(RUNTIME / 'compare/Planner.RehearsalCompare.runtimeconfig.json'), str(tool), 'inspect']
    result = subprocess.run(command, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=120)
    lines = result.stdout.decode('utf8', errors='replace').splitlines()
    pattern = r'Demo file (ROWS|LOG): allocated [0-9]+ MiB; max pages -?[0-9]+; growth [0-9]+; percent growth (True|False); recovery (SIMPLE|FULL|BULK_LOGGED); state ONLINE\.'
    if result.returncode or len(lines) != 2 or not all(re.fullmatch(pattern, line) for line in lines):
        raise ValueError('The demo storage inspection did not pass.')
    for line in lines: print(line)
    print('No database setting or service was changed.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'The demo storage inspection did not complete.')
        raise SystemExit(1)
