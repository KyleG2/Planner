#!/usr/bin/env python3
"""Upload and verify one specifically approved encrypted post-upgrade archive."""
import datetime as dt
import fcntl
import hashlib
import json
import os
import stat
import subprocess
import sys
from pathlib import Path

sys.dont_write_bytecode = True
RELEASE = Path('/opt/planner/releases/planner-personal-retained-20261208-review3')
OUTPUT = Path('/var/backups/planner/retained-postupgrade-check-20261208-v1')
NAME = 'planner-retained-20261208T211916Z-d87a3ee48107.tar.age'
EXPECTED = '2fd0585991c51e8b6e4e85c5e8d8ebffd648d119b99fa3f1b36ac1be4030b989'
MANIFEST_HASH = '110beafc44a3b0115c0c8c7c22478c49d6ac3da5c2db5a4a06d1ee69c37ef777'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def main():
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    current = Path('/opt/planner/current')
    if not current.is_symlink() or current.resolve() != RELEASE or digest(RELEASE / 'release.json') != MANIFEST_HASH:
        raise ValueError('The personal release changed.')
    for path in (OUTPUT.parent, OUTPUT):
        info = path.lstat()
        if not stat.S_ISDIR(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o077:
            raise ValueError('The private backup directory is unsafe.')
    archive = OUTPUT / NAME
    receipt = OUTPUT / 'local-receipt.json'
    for path in (archive, receipt):
        info = path.lstat()
        if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o077:
            raise ValueError('A local backup file is unsafe.')
    result = json.loads(receipt.read_text())
    if result.get('archive') != NAME or result.get('archiveSha256') != EXPECTED or digest(archive) != EXPECTED:
        raise ValueError('The approved archive does not match its receipt.')
    remote_receipt = OUTPUT / 'remote-receipt.json'
    if os.path.lexists(remote_receipt):
        raise ValueError('The remote verification receipt already exists.')
    sys.path.insert(0, str(RELEASE / 'ops'))
    import planner_server as server
    from retained_backup_verify import verify_remote_archive
    server.verify_release(RELEASE)
    config = server.read_config()
    if config.get('backupRemote') != 'personal:PlannerBackups':
        raise ValueError('The configured destination does not match the approved OneDrive folder.')
    remote = 'personal:PlannerBackups/' + NAME
    command = ['/usr/bin/rclone', 'copyto', '--config', str(server.ETC / 'rclone.conf'),
               '--immutable', '--', str(archive), remote]
    completed = subprocess.run(command, stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=1200)
    if completed.returncode:
        raise ValueError('The encrypted backup upload failed; retain the local archive.')
    verified = verify_remote_archive(archive, remote, server.ETC / 'rclone.conf')
    if verified != EXPECTED:
        raise ValueError('The remote backup checksum did not match.')
    fd = os.open(remote_receipt, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, 'w') as stream:
        json.dump({'archive': NAME, 'archiveSha256': verified,
                   'utc': dt.datetime.now(dt.timezone.utc).isoformat()}, stream, sort_keys=True)
        stream.flush(); os.fsync(stream.fileno())
    print('The approved encrypted post-upgrade archive was uploaded to OneDrive and its bytes verified.')
    print('The local archive, SQL backup, restricted restore and verification receipt were retained.')


if __name__ == '__main__':
    try:
        fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
        with os.fdopen(fd, 'w') as lock:
            info = os.fstat(lock.fileno())
            if not stat.S_ISREG(info.st_mode) or info.st_uid != 0 or info.st_mode & 0o022:
                raise ValueError('The deployment lock is unsafe.')
            fcntl.flock(lock, fcntl.LOCK_EX); main()
    except (OSError, ValueError, KeyError, TypeError, subprocess.TimeoutExpired) as error:
        print(str(error) if isinstance(error, ValueError) else 'The approved backup upload did not complete; retain local files.')
        raise SystemExit(1)
