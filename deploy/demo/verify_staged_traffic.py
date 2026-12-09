#!/usr/bin/env python3
"""Recheck a staged demo's per-visitor limiter on a loopback-only temporary service."""
import fcntl
import hashlib
import importlib.util
import json
import os
import socket
import stat
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
HELPER = Path('/opt/planner-stage-traffic-20261208-v1.py')
HELPER_HASH = '819c88561d45c7655e92de6abdc1ee45b96d17cb59a33adbba678c1b0bbc2517'
UNIT = 'planner-demo-traffic-test-20261208-review2'


def main():
    if os.geteuid() != 0 or HELPER.is_symlink() or hashlib.sha256(HELPER.read_bytes()).hexdigest() != HELPER_HASH:
        raise ValueError('The traffic-test helper is missing or changed.')
    spec = importlib.util.spec_from_file_location('verified_traffic_helper', HELPER)
    helper = importlib.util.module_from_spec(spec); spec.loader.exec_module(helper)
    if not (helper.BASE / 'current').is_symlink() or (helper.BASE / 'current').resolve() != helper.OLD:
        raise ValueError('The live demo release changed.')
    if helper.NEW.is_symlink() or not helper.NEW.is_dir() or helper.digest(helper.NEW / 'release.json') != helper.MANIFEST_HASH:
        raise ValueError('The staged demo release is missing or changed.')
    manifest = json.loads((helper.NEW / 'release.json').read_text())
    for relative, expected in manifest['files'].items():
        path = helper.NEW / relative
        if path.is_symlink() or not path.is_file() or helper.digest(path) != expected:
            raise ValueError('The staged demo release files changed.')
    actual = {path.relative_to(helper.NEW).as_posix() for path in helper.NEW.rglob('*') if path.is_file()}
    if actual != set(manifest['files']) | {'release.json'} or any(path.is_symlink() for path in helper.NEW.rglob('*')):
        raise ValueError('The staged demo release contains unexpected files.')
    original = Path('/etc/planner-demo/web.private.json')
    config = json.loads(original.read_text()); config['Kestrel']['Endpoints']['Http']['Url'] = 'http://127.0.0.1:' + str(helper.PORT)
    if helper.CONFIG.is_symlink() or helper.CONFIG.stat().st_uid != 0 or helper.CONFIG.stat().st_mode & 0o007 or json.loads(helper.CONFIG.read_text()) != config:
        raise ValueError('The isolated test configuration changed.')
    if subprocess.run(['systemctl', 'show', UNIT, '-p', 'LoadState', '--value'], stdout=subprocess.PIPE).stdout.strip() != b'not-found':
        raise ValueError('The traffic-test unit name is already in use.')
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', helper.PORT))
    command = ['systemd-run', '--unit=' + UNIT, '--property=Type=simple', '--property=User=planner-demo-web',
        '--property=Group=planner-demo-web', '--property=SupplementaryGroups=planner-demo-keys',
        '--property=WorkingDirectory=' + str(helper.NEW / 'web'), '--property=RuntimeMaxSec=120s',
        '--property=MemoryMax=512M', '--property=CPUQuota=50%', '--property=NoNewPrivileges=yes',
        '--setenv=ASPNETCORE_ENVIRONMENT=Production', '--setenv=PLANNER_CONFIG_FILE=' + str(helper.CONFIG),
        '--setenv=DOTNET_CLI_TELEMETRY_OPTOUT=1', '/usr/bin/dotnet', str(helper.NEW / 'web/Planner App.dll')]
    started = False
    try:
        helper.run(*command); started = True
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        for attempt in range(30):
            try:
                if helper.status(opener, '192.0.2.99') == 200: break
            except OSError:
                pass
            if attempt == 29: raise ValueError('The isolated demo did not start.')
            time.sleep(1)
        for _ in range(180):
            if helper.status(opener, '192.0.2.123') != 200:
                raise ValueError('The per-visitor limit rejected requests too early.')
        if helper.status(opener, '192.0.2.123') != 429 or helper.status(opener, '192.0.2.124') != 200:
            raise ValueError('The per-visitor request limit did not isolate visitors.')
        body_status = helper.status(opener, '192.0.2.125', 'POST', b'x' * (2097152 + 1))
    finally:
        if started: helper.run('systemctl', 'stop', UNIT)
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        helper.run('systemctl', 'is-active', '--quiet', service)
    print('The staged demo allowed 180 requests, returned 429 for the next, and allowed a different visitor.')
    print('The oversized unauthenticated application request returned HTTP', body_status, '(the proxy 413 check is separate).')
    print('The isolated test service is stopped; live services remain active.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'The isolated traffic test did not complete.')
        raise SystemExit(1)
