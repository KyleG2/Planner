#!/usr/bin/env python3
"""Apply the reviewed password-protected login/demo preview with retained rollback files."""
import fcntl
import hashlib
import importlib.util
import json
import os
import shutil
import stat
import subprocess
import sys
import time
import urllib.error
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
PREVIEW = Path('/etc/planner-demo/login-preview')
DEMO = Path('/opt/planner-demo/releases/planner-demo-feedback-20261207-review4')
PERSONAL = Path('/opt/planner/releases/planner-personal-retained-20261208-review3')
ROLLBACK = PREVIEW / 'applied-20261208-review4'
FILES = (
    (Path('/etc/planner/web.json'), PREVIEW / 'normal-web.private.json', 'normal-web.json'),
    (Path('/etc/planner-demo/web.private.json'), PREVIEW / 'demo-web.private.json', 'demo-web.json'),
    (Path('/etc/planner-demo/api.private.json'), PREVIEW / 'demo-api.private.json', 'demo-api.json'),
    (Path('/etc/caddy/Caddyfile'), PREVIEW / 'Caddyfile.proposed', 'Caddyfile'),
)
SERVICES = ('planner-web', 'planner-demo-api', 'planner-demo-web')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def run(*command, timeout=60):
    result = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout)
    if result.returncode:
        raise ValueError('A proxy or service operation failed.')


def private_file(path, *, caddy=False):
    info = path.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & (0o022 if caddy else 0o007):
        raise ValueError('A configuration file is missing or has unexpected permissions.')
    return info


def replace_with_retention(target, source, info, label):
    candidate = target.with_name(target.name + '.planner-' + label + '-20261208-review4')
    fd = os.open(candidate, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as output, source.open('rb') as incoming:
        shutil.copyfileobj(incoming, output)
        os.fchmod(output.fileno(), stat.S_IMODE(info.st_mode))
        os.fchown(output.fileno(), info.st_uid, info.st_gid)
        output.flush(); os.fsync(output.fileno())
    os.replace(candidate, target)


def page(url, host, expected):
    headers = {'Host': host, 'X-Forwarded-Proto': 'https'}
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    with opener.open(urllib.request.Request(url, headers=headers), timeout=5) as response:
        body = response.read(1024 * 1024)
        if response.status != 200 or any(text.encode() not in body for text in expected):
            raise ValueError('An integrated website check failed.')


def protected(host):
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    try:
        with opener.open('https://' + host + '/Account/Login' if host == 'kylesplanner.co.uk'
                         else 'https://' + host + '/Demo', timeout=8) as response:
            return response.status == 401
    except urllib.error.HTTPError as error:
        return error.code == 401
    except (OSError, ValueError):
        return False


def wait_for_page(url, host, expected):
    for attempt in range(20):
        try:
            page(url, host, expected)
            return
        except (OSError, ValueError):
            if attempt == 19:
                raise ValueError('A restarted website did not become ready.') from None
            time.sleep(2)


def main(check_only=False):
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    if PREVIEW.is_symlink() or not PREVIEW.is_dir() or PREVIEW.stat().st_uid != 0 or PREVIEW.stat().st_mode & 0o077:
        raise ValueError('The preview directory is unsafe.')
    if os.path.lexists(ROLLBACK):
        raise ValueError('The integration record already exists.')
    if not (Path('/opt/planner/current').is_symlink() and Path('/opt/planner/current').resolve() == PERSONAL and
            Path('/opt/planner-demo/current').is_symlink() and Path('/opt/planner-demo/current').resolve() == DEMO):
        raise ValueError('A Planner release changed.')
    if digest(PERSONAL / 'release.json') != '110beafc44a3b0115c0c8c7c22478c49d6ac3da5c2db5a4a06d1ee69c37ef777':
        raise ValueError('The personal release manifest changed.')
    manifest_path = DEMO / 'release.json'
    if digest(manifest_path) != 'b3acd117dbbb3d30aa36cfaf379816f56acf6333ed20d57e2459ddef52c65946':
        raise ValueError('The demo release manifest changed.')
    manifest = json.loads(manifest_path.read_text())
    helper_path = DEMO / 'ops/prepare_login_portal.py'
    if helper_path.is_symlink() or digest(helper_path) != manifest['files']['ops/prepare_login_portal.py']:
        raise ValueError('The login proposal helper changed.')
    spec = importlib.util.spec_from_file_location('verified_login_proposals', helper_path)
    helper = importlib.util.module_from_spec(spec); spec.loader.exec_module(helper)
    source = [helper.read_private(path) for path, _, _ in FILES[:3]]
    expected = helper.proposals(*source, 'kylesplanner.co.uk', 'demo.kylesplanner.co.uk')
    for _, proposed, key in FILES[:3]:
        if json.loads(proposed.read_text()) != expected[{'normal-web.json': 'normal-web.private.json',
             'demo-web.json': 'demo-web.private.json', 'demo-api.json': 'demo-api.private.json'}[key]]:
            raise ValueError('The login proposal no longer matches the live configuration.')
    if source[0].get('PlannerIdentity', {}).get('KeyRingPath') == source[1].get('PlannerIdentity', {}).get('KeyRingPath'):
        raise ValueError('Personal and demo login keys are not separate.')
    if digest(FILES[3][0]) != '75565e3f62b16bd3e8067162ac690aa2f818cc1ee3df4241463b46d91ed056b7' or \
       digest(FILES[3][1]) != 'b022d6501d8f2fc91c6f7b180bda867f300637d5897d2c22cd7c3e5b14bb7d3d':
        raise ValueError('The current or proposed proxy changed.')
    info = {target: private_file(target, caddy=(target == FILES[3][0])) for target, _, _ in FILES}
    for _, proposal, _ in FILES:
        private_file(proposal)
    for service in ('mssql-server', 'planner-api', *SERVICES, 'caddy'):
        run('systemctl', 'is-active', '--quiet', service, timeout=10)
    run('/usr/bin/caddy', 'validate', '--config', str(FILES[3][1]), '--adapter', 'caddyfile')
    for target, _, _ in FILES:
        for label in ('install', 'rollback'):
            if os.path.lexists(target.with_name(target.name + '.planner-' + label + '-20261208-review4')):
                raise ValueError('An integration temporary path already exists.')
    if check_only:
        print('Protected integration preflight passed; live configurations and services are unchanged.')
        return
    ROLLBACK.mkdir(mode=0o700)
    for target, _, name in FILES:
        with target.open('rb') as incoming, (ROLLBACK / name).open('xb') as output:
            shutil.copyfileobj(incoming, output)
        os.chmod(ROLLBACK / name, 0o600)
        if digest(target) != digest(ROLLBACK / name):
            raise ValueError('A retained configuration copy did not match.')
    applied = []
    step = 'installing configuration'
    try:
        for target, proposed, name in FILES[:3]:
            replace_with_retention(target, proposed, info[target], 'install'); applied.append((target, name))
        step = 'restarting services'
        run('systemctl', 'restart', *SERVICES)
        step = 'checking the personal login'
        wait_for_page('http://127.0.0.1:5080/Account/Login', 'kylesplanner.co.uk', ('Welcome back', 'https://demo.kylesplanner.co.uk/Demo'))
        step = 'checking the demo landing page'
        wait_for_page('http://127.0.0.1:5081/Demo', 'demo.kylesplanner.co.uk', ('Try Planner', 'https://kylesplanner.co.uk/Account/Login'))
        step = 'switching the protected proxy'
        target, proposed, name = FILES[3]
        replace_with_retention(target, proposed, info[target], 'install'); applied.append((target, name))
        run('systemctl', 'reload', 'caddy')
        step = 'checking protected HTTPS'
        for attempt in range(20):
            if protected('kylesplanner.co.uk') and protected('demo.kylesplanner.co.uk'):
                break
            if attempt == 19:
                raise ValueError('The protected HTTPS endpoints did not become ready.')
            time.sleep(3)
    except Exception:
        # Preserve the failed configuration snapshots, then restore every original.
        for target, name in reversed(applied):
            with target.open('rb') as incoming, (ROLLBACK / ('attempted-' + name)).open('xb') as output:
                shutil.copyfileobj(incoming, output)
            os.chmod(ROLLBACK / ('attempted-' + name), 0o600)
            replace_with_retention(target, ROLLBACK / name, info[target], 'rollback')
        if any(target == FILES[3][0] for target, _ in applied):
            run('systemctl', 'reload', 'caddy')
        if applied:
            run('systemctl', 'restart', *SERVICES)
        raise ValueError('Integration failed while ' + step + '; original configurations were restored. Check service health.') from None
    print('Protected login and demo hosts are integrated; both HTTPS review gates responded.')
    print('Original configurations retained in the private integration record.')


if __name__ == '__main__':
    try:
        if sys.argv[1:] not in ([], ['--check-only']):
            raise ValueError('Use --check-only or no arguments.')
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX)
            os.umask(0o077)
            main(check_only=(sys.argv[1:] == ['--check-only']))
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired, urllib.error.URLError) as error:
        print(str(error) if isinstance(error, ValueError) else 'Integration could not complete; inspect retained records.')
        raise SystemExit(1)
