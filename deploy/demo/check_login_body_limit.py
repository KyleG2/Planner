#!/usr/bin/env python3
"""Exercise the public login body-size matcher in an isolated loopback Caddy instance."""
import http.client
import os
import socket
import subprocess
import time
from pathlib import Path

ROOT = Path('/opt/planner-login-body-fixture-20261208-v1')
UNIT = 'planner-login-body-fixture-20261208-v1'
PORT = 59294
CONFIG = b'''{
    admin off
}
http://127.0.0.1:59294 {
    @signin {
        method POST
        path_regexp (?i)^/account/login/?$
    }
    request_body @signin {
        max_size 16384
    }
    respond "ok" 200
}
'''


def run(*args):
    result = subprocess.run(args, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=30)
    if result.returncode: raise ValueError('An isolated proxy operation failed.')


def status(path, size):
    connection = http.client.HTTPConnection('127.0.0.1', PORT, timeout=4)
    try:
        connection.putrequest('POST', path)
        connection.putheader('Content-Length', str(size))
        connection.putheader('Expect', '100-continue')
        connection.endheaders()
        return connection.getresponse().status
    finally:
        connection.close()


def main():
    if os.geteuid() != 0 or os.path.lexists(ROOT): raise ValueError('Use a new test record as root.')
    if subprocess.run(['systemctl', 'show', UNIT, '-p', 'LoadState', '--value'], stdout=subprocess.PIPE).stdout.strip() != b'not-found':
        raise ValueError('The test service name is already in use.')
    with socket.socket() as probe: probe.bind(('127.0.0.1', PORT))
    ROOT.mkdir(mode=0o755); ROOT.chmod(0o755)
    config = ROOT / 'Caddyfile'; config.write_bytes(CONFIG); config.chmod(0o644)
    run('/usr/bin/caddy', 'validate', '--config', str(config), '--adapter', 'caddyfile')
    started = False
    try:
        run('systemd-run', '--unit=' + UNIT, '--property=Type=simple', '--property=User=caddy',
            '--property=RuntimeMaxSec=60s', '--property=MemoryMax=128M', '--property=NoNewPrivileges=yes',
            '/usr/bin/caddy', 'run', '--config', str(config), '--adapter', 'caddyfile')
        started = True
        for attempt in range(20):
            try:
                if status('/other', 1) == 200: break
            except OSError: pass
            if attempt == 19: raise ValueError('The isolated proxy did not start.')
            time.sleep(1)
        if any(status(path, 16385) != 413 for path in ('/Account/Login', '/account/login', '/ACCOUNT/LOGIN/')):
            raise ValueError('The login body-size matcher failed.')
        if status('/other', 16385) != 200:
            raise ValueError('The login matcher affected an unrelated path.')
    finally:
        if started: run('systemctl', 'stop', UNIT)
    print('The isolated proxy rejected oversized login bodies without limiting unrelated paths.')
    print('The temporary test service is stopped; the live proxy was not changed.')


if __name__ == '__main__':
    try: main()
    except (OSError, ValueError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'The isolated proxy test failed.')
        raise SystemExit(1)
