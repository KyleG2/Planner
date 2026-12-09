#!/usr/bin/env python3
"""Stage and exercise a demo-only traffic-limit release on a loopback test port."""
import fcntl
import hashlib
import json
import os
import pwd
import grp
import shutil
import socket
import stat
import subprocess
import tarfile
import time
import urllib.error
import urllib.request
from pathlib import Path, PurePosixPath

NAME = 'planner-demo-traffic-20261208-review1'
ARCHIVE_HASH = 'c904c09a60c9dd9903268414ed82cdf185e2e16db3f0283120ffdeb55e458c5e'
MANIFEST_HASH = 'f5019746aa5e0450cf62c8b6a682693dd4e8053c2db33404c26c9052c8a93f55'
SCHEMA = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'
BASE = Path('/opt/planner-demo')
OLD = BASE / 'releases/planner-demo-feedback-20261207-review4'
NEW = BASE / 'releases' / NAME
INSPECTION = BASE / 'traffic-inspection-20261208-review1'
CONFIG = Path('/etc/planner-demo/traffic-test-20261208-review1.json')
UNIT = 'planner-demo-traffic-test-20261208-review1'
PORT = 59293


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def run(*arguments):
    result = subprocess.run(arguments, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    if result.returncode:
        raise ValueError('An isolated test operation failed.')


def status(opener, address, method='GET', data=None):
    headers = {'Host': 'demo.kylesplanner.co.uk', 'X-Forwarded-Proto': 'https', 'X-Forwarded-For': address}
    if data is not None:
        headers['Content-Type'] = 'application/x-www-form-urlencoded'
    path = '/Demo/Start' if method == 'POST' else '/health/live'
    request = urllib.request.Request('http://127.0.0.1:' + str(PORT) + path, data=data, headers=headers, method=method)
    try:
        with opener.open(request, timeout=4) as response:
            response.read()
            return response.status
    except urllib.error.HTTPError as error:
        return error.code


def main():
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    for directory in (BASE, BASE / 'releases', Path('/etc/planner-demo')):
        info = directory.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            raise ValueError('A required server directory is unsafe.')
    current = BASE / 'current'
    if not current.is_symlink() or current.resolve() != OLD:
        raise ValueError('The current demo release changed.')
    if json.loads((current / 'release.json').read_text()).get('schema') != SCHEMA:
        raise ValueError('The demo schema changed.')
    for path in (NEW, INSPECTION, CONFIG):
        if os.path.lexists(path):
            raise ValueError('A traffic-test path already exists.')
    if subprocess.run(['systemctl', 'show', UNIT, '-p', 'LoadState', '--value'], stdout=subprocess.PIPE).stdout.strip() != b'not-found':
        raise ValueError('The traffic-test unit name is already in use.')
    with socket.socket() as probe:
        probe.bind(('127.0.0.1', PORT))
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service)
    os.umask(0o077)
    INSPECTION.mkdir(mode=0o700)
    archive_path = INSPECTION / 'upload.tar.gz'
    with (Path('/home/ubuntu') / (NAME + '.tar.gz')).open('rb') as source, archive_path.open('xb') as target:
        shutil.copyfileobj(source, target)
    if digest(archive_path) != ARCHIVE_HASH:
        raise ValueError('The traffic release archive changed.')
    with tarfile.open(archive_path, 'r:gz') as archive:
        members = archive.getmembers(); actual = {}; seen = set()
        if len(members) > 2000:
            raise ValueError('The traffic release has too many entries.')
        for member in members:
            path = PurePosixPath(member.name); normalized = member.name.rstrip('/')
            if (path.is_absolute() or not path.parts or path.parts[0] != NAME or '..' in path.parts or
                    '\\' in member.name or str(path) != normalized or normalized in seen or
                    not (member.isdir() or member.isfile()) or member.size > 256 * 1024 * 1024):
                raise ValueError('The traffic release archive contains an unsafe entry.')
            seen.add(normalized)
            if member.isfile():
                with archive.extractfile(member) as stream:
                    actual['/'.join(path.parts[1:])] = hashlib.file_digest(stream, 'sha256').hexdigest()
        manifest_bytes = archive.extractfile(NAME + '/release.json').read()
        if hashlib.sha256(manifest_bytes).hexdigest() != MANIFEST_HASH:
            raise ValueError('The traffic release manifest changed.')
        manifest = json.loads(manifest_bytes)
        if manifest.get('release') != NAME or manifest.get('schema') != SCHEMA:
            raise ValueError('The traffic release identity or schema changed.')
        actual.pop('release.json', None)
        if actual != manifest.get('files'):
            raise ValueError('The traffic release files do not match.')
        for member in members:
            parts = PurePosixPath(member.name).parts
            target = NEW.joinpath(*parts[1:])
            if member.isdir():
                target.mkdir(parents=True, exist_ok=True, mode=0o755)
            else:
                target.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
                with archive.extractfile(member) as source, target.open('xb') as out:
                    shutil.copyfileobj(source, out)
        for path in (NEW, *NEW.rglob('*')):
            path.chmod(0o755 if path.is_dir() else 0o644)
        for relative, expected in manifest['files'].items():
            if digest(NEW / relative) != expected:
                raise ValueError('An extracted traffic release file changed.')
    original = Path('/etc/planner-demo/web.private.json')
    if original.is_symlink() or original.stat().st_uid != 0 or original.stat().st_mode & 0o007:
        raise ValueError('The demo configuration is unsafe.')
    config = json.loads(original.read_text())
    if config.get('PlannerDemo', {}).get('Enabled') is not True:
        raise ValueError('The demo is not enabled in its configuration.')
    config['Kestrel']['Endpoints']['Http']['Url'] = 'http://127.0.0.1:' + str(PORT)
    fd = os.open(CONFIG, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o640)
    with os.fdopen(fd, 'w') as stream:
        json.dump(config, stream)
        os.fchown(stream.fileno(), 0, grp.getgrnam('planner-demo-web').gr_gid)
        os.fchmod(stream.fileno(), 0o640)
    command = ['systemd-run', '--unit=' + UNIT, '--property=Type=simple', '--property=User=planner-demo-web',
        '--property=Group=planner-demo-web', '--property=SupplementaryGroups=planner-demo-keys',
        '--property=WorkingDirectory=' + str(NEW / 'web'), '--property=RuntimeMaxSec=120s',
        '--property=MemoryMax=512M', '--property=CPUQuota=50%', '--property=NoNewPrivileges=yes',
        '--setenv=ASPNETCORE_ENVIRONMENT=Production', '--setenv=PLANNER_CONFIG_FILE=' + str(CONFIG),
        '--setenv=DOTNET_CLI_TELEMETRY_OPTOUT=1', '/usr/bin/dotnet', str(NEW / 'web/Planner App.dll')]
    started = False
    try:
        run(*command); started = True
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}))
        for attempt in range(30):
            try:
                if status(opener, '192.0.2.99') == 200: break
            except OSError:
                pass
            if attempt == 29:
                raise ValueError('The isolated traffic-test website did not start.')
            time.sleep(1)
        for _ in range(180):
            if status(opener, '192.0.2.123') != 200:
                raise ValueError('The per-visitor limit rejected requests too early.')
        if status(opener, '192.0.2.123') != 429 or status(opener, '192.0.2.124') != 200:
            raise ValueError('The per-visitor limit did not isolate visitors correctly.')
        if status(opener, '192.0.2.125', 'POST', b'x' * (2 * 1024 * 1024 + 1)) != 413:
            raise ValueError('The oversized request body was not rejected.')
    finally:
        if started:
            run('systemctl', 'stop', UNIT)
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
        run('systemctl', 'is-active', '--quiet', service)
    print('Staged', len(actual), 'files and passed isolated per-visitor and oversized-body HTTP checks.')
    print('The temporary test service is stopped; the live demo and personal app were not switched.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX)
            main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired, tarfile.TarError) as error:
        print(str(error) if isinstance(error, ValueError) else 'Traffic staging failed; retain the test files for inspection.')
        raise SystemExit(1)
