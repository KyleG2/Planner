#!/usr/bin/env python3
"""Create and locally verify an encrypted upgraded-schema backup; never upload it."""
import datetime as dt
import fcntl
import hashlib
import json
import os
import pwd
import secrets
import stat
import sys
from pathlib import Path

sys.dont_write_bytecode = True
RELEASE = Path('/opt/planner/releases/planner-personal-retained-20261208-review3')
MANIFEST_HASH = '110beafc44a3b0115c0c8c7c22478c49d6ac3da5c2db5a4a06d1ee69c37ef777'
OUTPUT = Path('/var/backups/planner/retained-postupgrade-check-20261208-v1')


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def write_new(path, value):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump(value, stream, sort_keys=True)
        stream.flush(); os.fsync(stream.fileno())


def main():
    if os.geteuid() != 0 or os.path.lexists(OUTPUT):
        raise ValueError('The post-upgrade backup path already exists or root access is missing.')
    current = Path('/opt/planner/current')
    if not current.is_symlink() or current.resolve() != RELEASE or digest(RELEASE / 'release.json') != MANIFEST_HASH:
        raise ValueError('The upgraded personal release changed.')
    for path in (RELEASE, RELEASE / 'ops', OUTPUT.parent):
        info = path.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
            raise ValueError('A backup source directory is unsafe.')
    if OUTPUT.parent.stat().st_mode & 0o077:
        raise ValueError('The private backup directory is not restricted.')
    sys.path.insert(0, str(RELEASE / 'ops'))
    import planner_server as server
    import run_copy_rehearsal as rehearsal
    from retained_archive import encrypted_archive
    from retained_preupgrade import CURRENT_SCHEMA, run_integrity, snapshot_sources
    if server.verify_release(RELEASE).get('schema') != CURRENT_SCHEMA:
        raise ValueError('The upgraded schema is not the reviewed schema.')
    environment = rehearsal.admin_environment()
    for key in list(environment):
        if key.upper().startswith(('DOTNET_', 'COMPLUS_', 'COREHOST_', 'LD_')):
            environment.pop(key)
    environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'
    os.umask(0o077)
    target, backup_dir, data_dir = rehearsal.create_rehearsal_directories(pwd.getpwnam('mssql'))
    rehearsal.run_tool(['/usr/bin/dotnet', str(RELEASE / 'retained-restore/Planner.RehearsalRestore.dll'),
                        'PlannerDb', target, str(backup_dir), str(data_dir)], environment)
    inventory = run_integrity(['/usr/bin/dotnet', str(RELEASE / 'retained-integrity/Planner.RehearsalIntegrity.dll'),
                               target, '--current-inventory'], environment)
    raw = backup_dir / 'rehearsal-source.bak'; raw_hash = digest(raw)
    sources = (server.ETC, server.STATE, RELEASE)
    before = snapshot_sources(sources)
    OUTPUT.mkdir(mode=0o700)
    metadata = OUTPUT / 'metadata.json'; inventory_file = OUTPUT / 'inventory.json'
    write_new(metadata, {'schema': CURRENT_SCHEMA, 'databaseSha256': raw_hash, 'inventory': inventory})
    write_new(inventory_file, inventory)
    name = 'planner-retained-' + dt.datetime.now(dt.timezone.utc).strftime('%Y%m%dT%H%M%SZ') + '-' + secrets.token_hex(6) + '.tar.age'
    archive = OUTPUT / name
    archive_hash = encrypted_archive(archive, server.ETC / 'backup-recipient.txt',
        [(raw, 'database/PlannerDb.bak'), (metadata, 'database/metadata.json'),
         (inventory_file, 'database/inventory.json'), (server.ETC, 'etc/planner'),
         (server.STATE, 'var/lib/planner'), (RELEASE, 'release')])
    if digest(raw) != raw_hash or snapshot_sources(sources) != before or digest(archive) != archive_hash:
        raise ValueError('A backup source or archive changed during creation.')
    write_new(OUTPUT / 'local-receipt.json', {'archive': name, 'archiveSha256': archive_hash,
              'databaseSha256': raw_hash, 'schema': CURRENT_SCHEMA})
    print('The upgraded database backup was restored and passed integrity and owner-policy checks.')
    print('Encrypted archive:', archive)
    print('Archive SHA-256:', archive_hash)
    print('The encrypted archive has not been uploaded; all source files and the restricted restore were retained.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError) as error:
        print(str(error) if isinstance(error, ValueError) else 'Post-upgrade backup staging failed; retain all files.')
        raise SystemExit(1)
