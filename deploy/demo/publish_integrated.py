#!/usr/bin/env python3
"""Publish the reviewed login/demo routes with retained protected rollback configuration."""
import fcntl
import hashlib
import http.client
import importlib.util
import json
import os
import re
import shutil
import socket
import stat
import subprocess
import sys
import urllib.error
import urllib.request
from pathlib import Path

sys.dont_write_bytecode = True
CURRENT = Path('/etc/caddy/Caddyfile')
RECORD = Path('/etc/planner-demo/public-launch-20261208-v3')
PROXY_HASH = '06388bd58c92d4ac0e520f428e15065c155892cc52d74083b69c5d217c6a2545'
PERSONAL = Path('/opt/planner/releases/planner-personal-retained-20261208-review3')
DEMO = Path('/opt/planner-demo/releases/planner-demo-traffic-20261208-review1')
LIMITS = Path('/opt/planner-demo-limits-20261208-v1.py')
LIMIT_HASH = '8624cb30a5b652dc4c34965d4e1fb730355f9f9738bfc68bfccbeae0a854cf88'
BACKUP = Path('/var/backups/planner/retained-postupgrade-check-20261208-v1')
BACKUP_HASH = '2fd0585991c51e8b6e4e85c5e8d8ebffd648d119b99fa3f1b36ac1be4030b989'


def digest(path):
    with path.open('rb') as stream: return hashlib.file_digest(stream, 'sha256').hexdigest()


def run(*args, input=None, timeout=60):
    result = subprocess.run(args, input=input, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=timeout)
    if result.returncode: raise ValueError('A launch preflight or service check failed.')
    return result.stdout


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl): return None


def request(url, data=None):
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), NoRedirect())
    req = urllib.request.Request(url, data=data, method='POST' if data is not None else 'GET')
    try:
        with opener.open(req, timeout=10) as response:
            return response.status, response.headers, response.read(1024 * 1024)
    except urllib.error.HTTPError as error:
        return error.code, error.headers, b''


def oversized_status(host, path, size):
    # Caddy rejects an oversized Content-Length before reading the body. Using
    # HTTP/1.1 and Expect avoids a broken pipe from sending bytes after rejection.
    connection = http.client.HTTPSConnection(host, timeout=10)
    try:
        connection.putrequest('POST', path)
        connection.putheader('Content-Length', str(size))
        connection.putheader('Expect', '100-continue')
        connection.endheaders()
        return connection.getresponse().status
    finally:
        connection.close()


def replace(target, source, info, suffix):
    temp = target.with_name(target.name + '.planner-public-' + suffix + '-20261208-v3')
    fd = os.open(temp, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'wb') as output, source.open('rb') as incoming:
        shutil.copyfileobj(incoming, output)
        os.fchmod(output.fileno(), stat.S_IMODE(info.st_mode)); os.fchown(output.fileno(), info.st_uid, info.st_gid)
        output.flush(); os.fsync(output.fileno())
    os.replace(temp, target)


def public_config(old):
    auth_pattern = rb'(?m)^[ \t]*basic_auth[ \t]*\{[ \t]*\n[ \t]*[A-Za-z0-9_-]+[ \t]+\$2[aby]\$[0-9]{2}\$[./A-Za-z0-9]{53}[ \t]*\n[ \t]*\}[ \t]*\n'
    proposed, removed = re.subn(auth_pattern, b'', old)
    if removed != 2 or b'max_size 2097152' not in proposed:
        raise ValueError('The review gates or demo body cap differ from the reviewed configuration.')
    main_pattern = rb'(?m)^(kylesplanner\.co\.uk[ \t]*\{[ \t]*\n[ \t]*bind[ \t]+51\.68\.213\.0[ \t]*\n)'
    extra = rb'\1    @signin {\n        method POST\n        path_regexp (?i)^/account/login/?$\n    }\n    request_body @signin {\n        max_size 16384\n    }\n'
    proposed, inserted = re.subn(main_pattern, extra, proposed)
    if inserted != 1: raise ValueError('The main login proxy block is unexpected.')
    return proposed


def check_database():
    kit = Path('/opt/planner-app-copy-20261208-v1/unpacked/planner-app-copy-20261208-v1')
    helper_path = kit / 'prepare_app_copy.py'
    if (helper_path.is_symlink() or digest(helper_path) != '7ae4a91a362d6deb8be0760f45d8382bdb33f87e41ea0b4ac25df7ea4fa224cf' or
            digest(kit / 'manifest.json') != 'f7c80ceb3c65d5b207f5a6da54853518be7b53a48bea595cef43cee446816955'):
        raise ValueError('The database inspection helper changed.')
    spec = importlib.util.spec_from_file_location('verified_public_capacity_helper', helper_path)
    helper = importlib.util.module_from_spec(spec); spec.loader.exec_module(helper)
    helper.verify_kit(kit, 'f7c80ceb3c65d5b207f5a6da54853518be7b53a48bea595cef43cee446816955',
                      {'prepare_app_copy.py', 'appcopy/Planner.RehearsalAppCopy.dll'})
    root = Path('/opt/planner-demo-capacity-limit-20261208-v1/compare')
    tool = root / 'Planner.DemoCapacity.dll'
    if tool.is_symlink() or digest(tool) != '97a6e0a8c878defe318f1da55594e5093cc8d18ae17316e695e6af557da7b8b9':
        raise ValueError('The demo capacity checker changed.')
    environment = helper.administrator_environment()
    for key in list(environment):
        if key.upper().startswith(('DOTNET_', 'COMPLUS_', 'COREHOST_', 'LD_')): environment.pop(key)
    environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    command = ['/usr/bin/dotnet', 'exec', '--depsfile', str(root / 'Planner.RehearsalCompare.deps.json'),
               '--runtimeconfig', str(root / 'Planner.RehearsalCompare.runtimeconfig.json'), str(tool), 'inspect']
    result = subprocess.run(command, env=environment, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=120)
    lines = result.stdout.decode('utf8', errors='replace').splitlines()
    pattern = r'Demo file (ROWS|LOG): allocated [0-9]+ MiB; max pages ([0-9]+); growth [0-9]+; percent growth (True|False); recovery SIMPLE; state ONLINE\.'
    parsed = [re.fullmatch(pattern, line) for line in lines]
    if result.returncode or len(parsed) != 2 or any(match is None for match in parsed):
        raise ValueError('The demo storage limits could not be verified.')
    if {match.group(1): int(match.group(2)) for match in parsed} != {'ROWS': 65536, 'LOG': 32768}:
        raise ValueError('The demo storage limits changed.')


def main(check_only):
    if os.geteuid() != 0 or os.path.lexists(RECORD):
        raise ValueError('The public-launch record already exists or root access is missing.')
    if not Path('/opt/planner/current').is_symlink() or Path('/opt/planner/current').resolve() != PERSONAL:
        raise ValueError('The personal release changed.')
    if not Path('/opt/planner-demo/current').is_symlink() or Path('/opt/planner-demo/current').resolve() != DEMO:
        raise ValueError('The demo release changed.')
    if digest(PERSONAL / 'release.json') != '110beafc44a3b0115c0c8c7c22478c49d6ac3da5c2db5a4a06d1ee69c37ef777' or \
       digest(DEMO / 'release.json') != 'f5019746aa5e0450cf62c8b6a682693dd4e8053c2db33404c26c9052c8a93f55':
        raise ValueError('A release manifest changed.')
    for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy', 'planner-backup.timer'):
        run('systemctl', 'is-active', '--quiet', service, timeout=10)
    if LIMITS.is_symlink() or digest(LIMITS) != LIMIT_HASH:
        raise ValueError('The demo resource checker changed.')
    spec = importlib.util.spec_from_file_location('verified_public_demo_limits', LIMITS)
    limits = importlib.util.module_from_spec(spec); spec.loader.exec_module(limits); limits.check_cgroups()
    check_database()
    receipt = json.loads((BACKUP / 'remote-receipt.json').read_text())
    archive = BACKUP / receipt['archive']
    if receipt.get('archiveSha256') != BACKUP_HASH or archive.parent != BACKUP or archive.is_symlink() or digest(archive) != BACKUP_HASH:
        raise ValueError('The verified post-upgrade backup could not be confirmed.')
    if shutil.disk_usage('/var/backups/planner').free < 4 * 1024**3:
        raise ValueError('The server does not have the reviewed free-space reserve.')
    for host in ('kylesplanner.co.uk', 'demo.kylesplanner.co.uk'):
        if '51.68.213.0' not in {entry[4][0] for entry in socket.getaddrinfo(host, 443, socket.AF_INET, socket.SOCK_STREAM)}:
            raise ValueError('A public hostname does not point to the reviewed server.')
    if request('https://kylesplanner.co.uk/Account/Login')[0] != 401 or request('https://demo.kylesplanner.co.uk/Demo')[0] != 401:
        raise ValueError('The protected review gates changed.')
    info = CURRENT.lstat()
    if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022 or digest(CURRENT) != PROXY_HASH:
        raise ValueError('The reviewed proxy configuration changed.')
    old = CURRENT.read_bytes()
    proposed = public_config(old)
    for suffix in ('install', 'rollback'):
        if os.path.lexists(CURRENT.with_name(CURRENT.name + '.planner-public-' + suffix + '-20261208-v3')):
            raise ValueError('A pending public proxy path already exists.')
    run('/usr/bin/caddy', 'validate', '--config', '/dev/stdin', '--adapter', 'caddyfile', input=proposed)
    if check_only:
        print('Public launch preflight passed; both review gates remain active.')
        return
    os.umask(0o077); RECORD.mkdir(mode=0o700)
    (RECORD / 'protected-original').write_bytes(old)
    (RECORD / 'public-proposed').write_bytes(proposed)
    changed = False
    stage = 'proxy installation'
    try:
        replace(CURRENT, RECORD / 'public-proposed', info, 'install'); changed = True
        run('systemctl', 'reload', 'caddy')
        stage = 'public login'
        code, _, body = request('https://kylesplanner.co.uk/Account/Login')
        if code != 200 or b'Welcome back' not in body or b'https://demo.kylesplanner.co.uk/Demo' not in body:
            raise ValueError('The public login returned HTTP ' + str(code) + ' or did not contain the expected links.')
        stage = 'public demo landing'
        code, _, body = request('https://demo.kylesplanner.co.uk/Demo')
        if code != 200 or b'Try Planner' not in body or b'https://kylesplanner.co.uk/Account/Login' not in body:
            raise ValueError('The public demo returned HTTP ' + str(code) + ' or did not contain the expected links.')
        stage = 'legacy demo link'
        code, headers, _ = request('https://kylesplanner.co.uk/Demo?to=routines')
        if code != 302 or headers.get('Location') != 'https://demo.kylesplanner.co.uk/Demo?to=routines':
            raise ValueError('The legacy demo link returned HTTP ' + str(code) + ' or a different destination.')
        stage = 'demo body-size cap'
        demo_body_status = oversized_status('demo.kylesplanner.co.uk', '/Demo/Start', 2097152 + 1)
        if demo_body_status != 413:
            raise ValueError('The public demo body-size check returned HTTP ' + str(demo_body_status) + '.')
        stage = 'login body-size cap'
        login_body_status = oversized_status('kylesplanner.co.uk', '/Account/Login', 16384 + 1)
        if login_body_status != 413:
            raise ValueError('The public login body-size check returned HTTP ' + str(login_body_status) + '.')
        stage = 'service health'
        for service in ('planner-web', 'planner-api', 'planner-demo-web', 'planner-demo-api', 'mssql-server', 'caddy'):
            run('systemctl', 'is-active', '--quiet', service, timeout=10)
    except Exception as error:
        if changed:
            with CURRENT.open('rb') as source, (RECORD / 'attempted').open('xb') as target:
                shutil.copyfileobj(source, target)
            replace(CURRENT, RECORD / 'protected-original', info, 'rollback')
            run('systemctl', 'reload', 'caddy')
        detail = str(error) if isinstance(error, ValueError) else type(error).__name__
        raise ValueError('Public launch failed during ' + stage + ': ' + detail + ' The protected proxy was restored.') from None
    print('Public login and demo routes are active; HTTPS, legacy links and request-body caps passed.')
    print('The prior protected configuration was retained for rollback.')


if __name__ == '__main__':
    try:
        if sys.argv[1:] not in ([], ['--check-only']): raise ValueError('Use --check-only or no arguments.')
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main(check_only=(sys.argv[1:] == ['--check-only']))
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired, urllib.error.URLError) as error:
        print(str(error) if isinstance(error, ValueError) else 'Public launch could not complete; inspect the retained record.')
        raise SystemExit(1)
