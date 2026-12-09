#!/usr/bin/env python3
"""Switch the protected demo to the verified traffic-limited release, retaining rollback."""
import fcntl
import hashlib
import importlib.util
import json
import os
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
BASE = Path('/opt/planner-demo')
OLD = BASE / 'releases/planner-demo-feedback-20261207-review4'
NEW = BASE / 'releases/planner-demo-traffic-20261208-review1'
CURRENT = BASE / 'current'
PENDING = BASE / 'current.next'
BACKUP = BASE / 'current.before-traffic-20261208-review1'
ROLLBACK = BASE / 'current.rollback-traffic-20261208-review1'
MANIFEST_HASH = 'f5019746aa5e0450cf62c8b6a682693dd4e8053c2db33404c26c9052c8a93f55'
OLD_MANIFEST_HASH = 'b3acd117dbbb3d30aa36cfaf379816f56acf6333ed20d57e2459ddef52c65946'
SCHEMA = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'
LIMIT_HELPER = Path('/opt/planner-demo-limits-20261208-v1.py')
LIMIT_HELPER_HASH = '8624cb30a5b652dc4c34965d4e1fb730355f9f9738bfc68bfccbeae0a854cf88'
PROXY_HASH = '06388bd58c92d4ac0e520f428e15065c155892cc52d74083b69c5d217c6a2545'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def run(*args):
    result = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    if result.returncode:
        raise ValueError('A demo service check failed.')


def check_site():
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    request = urllib.request.Request('http://127.0.0.1:5081/Demo',
        headers={'Host': 'demo.kylesplanner.co.uk', 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': '192.0.2.150'})
    for attempt in range(25):
        try:
            with opener.open(request, timeout=4) as response:
                body = response.read(1024 * 1024)
                if response.status == 200 and b'Try Planner' in body and b'https://kylesplanner.co.uk/Account/Login' in body:
                    break
        except OSError:
            pass
        if attempt == 24: raise ValueError('The demo landing page did not become ready.')
        time.sleep(2)
    with opener.open('https://localhost:7188/health/live', timeout=5) as response:
        if response.status != 200: raise ValueError('The demo API health check failed.')
    for host, path in (('kylesplanner.co.uk', '/Account/Login'), ('demo.kylesplanner.co.uk', '/Demo')):
        try:
            with opener.open('https://' + host + path, timeout=5):
                raise ValueError('A review gate is not active.')
        except urllib.error.HTTPError as error:
            if error.code != 401: raise ValueError('A protected route returned an unexpected status.') from None
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service)


def main():
    if os.geteuid() != 0 or not CURRENT.is_symlink() or CURRENT.resolve() != OLD:
        raise ValueError('The current demo release changed.')
    if any(os.path.lexists(path) for path in (PENDING, BACKUP, ROLLBACK)):
        raise ValueError('A pending or retained traffic switch already exists.')
    for directory in (BASE, BASE / 'releases', OLD, NEW):
        info = directory.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            raise ValueError('A release directory is unsafe.')
    if digest(OLD / 'release.json') != OLD_MANIFEST_HASH or digest(NEW / 'release.json') != MANIFEST_HASH:
        raise ValueError('A demo release manifest changed.')
    old, new = (json.loads((release / 'release.json').read_text()) for release in (OLD, NEW))
    if old.get('schema') != SCHEMA or new.get('schema') != SCHEMA or new.get('baseRelease') != OLD.name:
        raise ValueError('The reviewed demo schema or base release changed.')
    for relative, expected in new['files'].items():
        path = NEW / relative
        if path.is_symlink() or not path.is_file() or path.stat().st_uid != 0 or path.stat().st_mode & 0o022 or digest(path) != expected:
            raise ValueError('A staged demo release file changed.')
    actual = {path.relative_to(NEW).as_posix() for path in NEW.rglob('*') if path.is_file()}
    if actual != set(new['files']) | {'release.json'} or any(path.is_symlink() for path in NEW.rglob('*')):
        raise ValueError('The staged demo contains unexpected files.')
    if any(new['files'].get(name) != value for name, value in old['files'].items() if not name.startswith('web/')):
        raise ValueError('The demo API or supporting files unexpectedly changed.')
    if LIMIT_HELPER.is_symlink() or digest(LIMIT_HELPER) != LIMIT_HELPER_HASH:
        raise ValueError('The demo resource checker changed.')
    if digest(Path('/etc/caddy/Caddyfile')) != PROXY_HASH:
        raise ValueError('The protected request-limiting proxy changed.')
    spec = importlib.util.spec_from_file_location('verified_demo_limits', LIMIT_HELPER)
    limits = importlib.util.module_from_spec(spec); spec.loader.exec_module(limits)
    limits.check_cgroups(); check_site()
    os.symlink(str(OLD), BACKUP); os.symlink(str(NEW), PENDING)
    switched = False
    try:
        os.replace(PENDING, CURRENT); switched = True
        run('systemctl', 'restart', 'planner-demo-api', 'planner-demo-web')
        check_site(); limits.check_cgroups()
    except Exception:
        if switched:
            os.symlink(str(OLD), ROLLBACK)
            os.replace(ROLLBACK, CURRENT)
            run('systemctl', 'restart', 'planner-demo-api', 'planner-demo-web')
            check_site(); limits.check_cgroups()
        raise ValueError('The traffic release failed; the previous protected demo was restored.') from None
    print('The traffic-limited demo is active; the original release and rollback link were retained.')
    print('Personal and demo services, review gates and demo control-group limits passed checks.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired, urllib.error.URLError) as error:
        print(str(error) if isinstance(error, ValueError) else 'The demo traffic switch did not complete.')
        raise SystemExit(1)
