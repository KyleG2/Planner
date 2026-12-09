#!/usr/bin/env python3
"""Apply bounded resources only to the protected demo; retain a rollback record."""
import fcntl
import hashlib
import os
import shutil
import stat
import subprocess
import time
import urllib.request
from pathlib import Path

SOURCE = Path('/opt/planner-demo-resource-limits-20261208-v1.conf')
EXPECTED = 'f213b4e12f611538536411c46ded399a0cd73c0b45340b7d8d254edabe40af3d'
BASE = Path('/opt/planner-demo-resource-record-20261208-v1')
SERVICES = ('planner-demo-web', 'planner-demo-api')
UNIT_ROOT = Path('/etc/systemd/system')


def run(*args, capture=False, timeout=60):
    result = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout)
    if result.returncode:
        raise ValueError('A service or resource check failed.')
    return result.stdout.decode().strip() if capture else ''


def check_ready():
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
    request = urllib.request.Request('http://127.0.0.1:5081/Demo',
        headers={'Host': 'demo.kylesplanner.co.uk', 'X-Forwarded-Proto': 'https'})
    for attempt in range(20):
        try:
            with opener.open(request, timeout=3) as response:
                if response.status == 200 and b'Try Planner' in response.read(1024 * 1024):
                    break
        except OSError:
            pass
        if attempt == 19:
            raise ValueError('The demo website did not become ready.')
        time.sleep(2)
    for service in ('planner-demo-api', 'planner-demo-web', 'planner-api', 'planner-web', 'mssql-server', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service, timeout=10)


def check_cgroups():
    for service in SERVICES:
        group = run('systemctl', 'show', service, '-p', 'ControlGroup', '--value', capture=True)
        if group != '/system.slice/' + service + '.service':
            raise ValueError('The demo service uses an unexpected control group.')
        root = Path('/sys/fs/cgroup') / group.lstrip('/')
        if (root / 'memory.high').read_text().strip() != str(512 * 1024 * 1024):
            raise ValueError('The demo memory throttle is not active.')
        if (root / 'memory.max').read_text().strip() != str(768 * 1024 * 1024):
            raise ValueError('The demo memory ceiling is not active.')
        quota, period = (root / 'cpu.max').read_text().split()
        if quota == 'max' or int(quota) != int(period):
            raise ValueError('The demo CPU ceiling is not active.')
        if (root / 'pids.max').read_text().strip() != '256':
            raise ValueError('The demo task limit is not active.')


def main():
    if os.geteuid() != 0 or os.path.lexists(BASE):
        raise ValueError('The operation must be run once as root with a new record path.')
    if SOURCE.is_symlink() or not SOURCE.is_file() or SOURCE.stat().st_uid != 0 or SOURCE.stat().st_mode & 0o022:
        raise ValueError('The reviewed limits file is unsafe.')
    if hashlib.sha256(SOURCE.read_bytes()).hexdigest() != EXPECTED:
        raise ValueError('The reviewed limits file changed.')
    if Path('/opt/planner-demo/current').resolve() != Path('/opt/planner-demo/releases/planner-demo-feedback-20261207-review4'):
        raise ValueError('The demo release changed.')
    for service in ('planner-demo-api', 'planner-demo-web', 'planner-api', 'planner-web', 'mssql-server', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service, timeout=10)
    targets = []
    for service in SERVICES:
        directory = UNIT_ROOT / (service + '.service.d')
        if os.path.lexists(directory) and (directory.is_symlink() or not directory.is_dir()
                or directory.stat().st_uid != 0 or directory.stat().st_mode & 0o022):
            raise ValueError('A demo service drop-in directory is unsafe.')
        target = directory / '90-planner-resource-limits.conf'
        if os.path.lexists(target):
            raise ValueError('A demo limit drop-in already exists.')
        targets.append(target)
    os.umask(0o077)
    BASE.mkdir(mode=0o700)
    created = []
    try:
        for target in targets:
            if not target.parent.exists():
                target.parent.mkdir(mode=0o755)
                target.parent.chmod(0o755)
            fd = os.open(target, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o644)
            with os.fdopen(fd, 'wb') as out, SOURCE.open('rb') as source:
                created.append(target)
                shutil.copyfileobj(source, out)
                os.fchmod(out.fileno(), 0o644)
        run('systemctl', 'daemon-reload')
        run('systemctl', 'restart', *SERVICES)
        check_ready(); check_cgroups()
    except Exception:
        for target in created:
            saved = BASE / (target.parent.name + '.attempted.conf')
            with target.open('rb') as src, saved.open('xb') as out:
                shutil.copyfileobj(src, out)
            candidate = target.with_name(target.name + '.rollback')
            with candidate.open('x') as out:
                out.write('[Service]\nCPUQuota=\nMemoryHigh=infinity\nMemoryMax=infinity\nTasksMax=\n')
            candidate.chmod(0o644)
            os.replace(candidate, target)
        run('systemctl', 'daemon-reload')
        run('systemctl', 'restart', *SERVICES)
        check_ready()
        raise ValueError('Demo limits did not pass; previous resource settings were restored.') from None
    print('Demo CPU, memory and task limits are active and confirmed in the kernel control groups.')
    print('Both demo services and the personal planner are healthy.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX)
            main()
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError)
              else 'The demo resource change did not complete; inspect the retained record and service health.')
        raise SystemExit(1)
