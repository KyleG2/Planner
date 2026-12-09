#!/usr/bin/env python3
"""Install a demo-only proxy body-size cap, retaining the prior protected configuration."""
import fcntl
import hashlib
import os
import re
import shutil
import stat
import subprocess
import urllib.error
import urllib.request
from pathlib import Path

CURRENT = Path('/etc/caddy/Caddyfile')
RECORD = Path('/etc/planner-demo/body-limit-20261208-v1')
EXPECTED = 'b022d6501d8f2fc91c6f7b180bda867f300637d5897d2c22cd7c3e5b14bb7d3d'


def run(*arguments):
    result = subprocess.run(arguments, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    if result.returncode:
        raise ValueError('A proxy or service check failed.')


def replace(target, source, info, label):
    temp = target.with_name(target.name + '.planner-body-' + label + '-20261208-v1')
    fd = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as output, source.open('rb') as incoming:
        shutil.copyfileobj(incoming, output)
        os.fchmod(output.fileno(), stat.S_IMODE(info.st_mode)); os.fchown(output.fileno(), info.st_uid, info.st_gid)
        output.flush(); os.fsync(output.fileno())
    os.replace(temp, target)


def status(url, data=None):
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    request = urllib.request.Request(url, data=data, method='POST' if data is not None else 'GET')
    try:
        with opener.open(request, timeout=10) as response:
            return response.status
    except urllib.error.HTTPError as error:
        return error.code


def main():
    if os.geteuid() != 0 or os.path.lexists(RECORD):
        raise ValueError('Run once as root with a new record path.')
    info = CURRENT.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
        raise ValueError('The current proxy configuration is unsafe.')
    original = CURRENT.read_bytes()
    if hashlib.sha256(original).hexdigest() != EXPECTED:
        raise ValueError('The integrated proxy configuration changed.')
    pattern = rb'(?m)^(demo\.kylesplanner\.co\.uk\s*\{\s*\n\s*bind\s+51\.68\.213\.0\s*\n)'
    proposed, count = re.subn(pattern, rb'\1    request_body {\n        max_size 2097152\n    }\n', original)
    if count != 1:
        raise ValueError('The reviewed demo proxy block is not present exactly once.')
    for label in ('install', 'rollback'):
        if os.path.lexists(CURRENT.with_name(CURRENT.name + '.planner-body-' + label + '-20261208-v1')):
            raise ValueError('A pending proxy update needs inspection.')
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service)
    os.umask(0o077); RECORD.mkdir(mode=0o700)
    (RECORD / 'original').write_bytes(original)
    (RECORD / 'proposed').write_bytes(proposed)
    run('/usr/bin/caddy', 'validate', '--config', str(RECORD / 'proposed'), '--adapter', 'caddyfile')
    changed = False
    try:
        replace(CURRENT, RECORD / 'proposed', info, 'install'); changed = True
        run('systemctl', 'reload', 'caddy')
        if (status('https://kylesplanner.co.uk/Account/Login') != 401 or
            status('https://demo.kylesplanner.co.uk/Demo') != 401 or
            status('https://demo.kylesplanner.co.uk/Demo/Start', b'x' * (2097152 + 1)) != 413):
            raise ValueError('Protected routing or the demo body-size cap did not pass.')
        for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'caddy'):
            run('systemctl', 'is-active', '--quiet', service)
    except Exception:
        if changed:
            with CURRENT.open('rb') as source, (RECORD / 'attempted').open('xb') as target:
                shutil.copyfileobj(source, target)
            replace(CURRENT, RECORD / 'original', info, 'rollback')
            run('systemctl', 'reload', 'caddy')
        raise ValueError('The proxy body limit failed; the original configuration was restored.') from None
    print('Demo requests larger than 2 MiB are rejected at the proxy; both review gates remain active.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX)
            main()
    except (OSError, ValueError, subprocess.TimeoutExpired, urllib.error.URLError) as error:
        print(str(error) if isinstance(error, ValueError) else 'The proxy body-limit operation did not complete.')
        raise SystemExit(1)
