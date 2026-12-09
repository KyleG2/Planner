#!/usr/bin/env python3
"""Read-only preflight for the staged personal upgrade. Do not print private configuration."""
import importlib.util
import json
import os
import shutil
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
BASE = Path('/opt/planner-personal-upgrade-stage-20261208-review3')
RELEASE = BASE / 'planner-personal-retained-20261208-review3'
MIGRATION = BASE / 'reviewed-migration.sql'
OLD = Path('/opt/planner/releases/planner-day-plan-review-20261011')


def main():
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    for path in (BASE, RELEASE, RELEASE / 'ops'):
        info = path.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            raise ValueError('A staging directory is unsafe.')
    sys.path.insert(0, str(RELEASE / 'ops'))
    import planner_server as server
    from retained_preupgrade import LEGACY_SCHEMA, CURRENT_SCHEMA

    current = server.INSTALL / 'current'
    if not current.is_symlink() or current.resolve() != OLD:
        raise ValueError('The running personal release changed.')
    manifest = server.verify_release(RELEASE)
    if manifest.get('schema') != CURRENT_SCHEMA:
        raise ValueError('The staged release schema differs from the reviewed target.')
    if server.verify_release(current).get('schema') != LEGACY_SCHEMA:
        raise ValueError('The running release schema differs from the reviewed source.')
    previous = json.loads((server.STATE / 'deployment.json').read_text())
    if previous.get('release') != OLD.name or previous.get('schema') != LEGACY_SCHEMA:
        raise ValueError('The recorded personal deployment changed.')
    if os.path.lexists(server.STATE / 'pending-migration.json'):
        raise ValueError('An existing migration marker needs review.')
    server.preflight_retained_migration(RELEASE, MIGRATION, previous, manifest)
    for service in ('mssql-server', 'planner-api', 'planner-web', 'planner-demo-api', 'planner-demo-web', 'caddy'):
        if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode:
            raise ValueError('A required service is not active: ' + service)
    for user, path in (('planner-web', '/etc/planner/web.json'), ('planner-api', '/etc/planner/api.json'),
                       ('planner-api', '/etc/planner/api-tls/server.crt'), ('planner-api', '/etc/planner/api-tls/server.key'),
                       ('planner-web', '/etc/planner/login-keys/protection.key'),
                       ('planner-api', '/etc/planner/login-keys/protection.key')):
        if subprocess.run(['sudo', '-n', '-u', user, 'test', '-r', path], timeout=10).returncode:
            raise ValueError('A personal service cannot read its protected configuration or keys.')
    if shutil.disk_usage('/var/opt/mssql/data').free < 4 * 1024**3:
        raise ValueError('There is less than 4 GiB free for the fresh backup and restore.')
    if shutil.disk_usage('/var/backups/planner').free < 4 * 1024**3:
        raise ValueError('There is less than 4 GiB free for the retained archive.')
    config = server.read_config()
    if config.get('backupRemote') != 'personal:PlannerBackups':
        raise ValueError('The configured backup destination differs from the authorized destination.')
    for path in (server.ETC / 'backup-recipient.txt', server.ETC / 'rclone.conf'):
        if path.is_symlink() or not path.is_file() or path.stat().st_uid != 0:
            raise ValueError('A backup configuration file is missing or unsafe.')
    available = subprocess.run(['/usr/bin/rclone', 'about', '--json', '--config', str(server.ETC / 'rclone.conf'),
                                '--', config['backupRemote']], stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=60)
    if available.returncode or type(json.loads(available.stdout).get('free')) is not int:
        raise ValueError('The off-server backup capacity could not be verified.')
    print('Staged and current releases, reviewed migration, service access, storage and backup destination passed preflight.')
    print('No service, database or live configuration was changed.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired):
        print('Upgrade preflight did not pass; the live planner was not changed.')
        raise SystemExit(1)
