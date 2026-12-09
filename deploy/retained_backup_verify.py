"""Compare a remote encrypted backup stream with a local archive without deleting files.

This is a building block, not a complete backup command. The caller must verify that the archive,
configuration and remote destination are trusted and that the remote upload was authorized.
"""
import hashlib
import os
import stat
import subprocess
from pathlib import Path


def _identity(info):
    return info.st_dev, info.st_ino, info.st_size, info.st_mtime_ns


def verify_remote_archive(archive, remote, config, *, rclone_command=('/usr/bin/rclone',)):
    """Stream remote bytes, compare length and SHA-256, and retain every local file.

    No temporary download is created. The caller must keep the local archive and its parent
    directory trusted and stable while the comparison runs.
    """
    archive = Path(archive)
    config = Path(config)
    if not archive.is_absolute() or archive.is_symlink() or not archive.is_file():
        raise ValueError('The local archive is missing, linked or not an ordinary file.')
    if not config.is_absolute() or config.is_symlink() or not config.is_file():
        raise ValueError('The backup configuration is missing or linked.')
    if not isinstance(remote, str) or not remote or any(ord(c) < 32 or ord(c) == 127 for c in remote) or not rclone_command:
        raise ValueError('The remote archive location is invalid.')
    flags = os.O_RDONLY | getattr(os, 'O_NOFOLLOW', 0)
    fd = os.open(archive, flags)
    with os.fdopen(fd, 'rb') as local:
        before = os.fstat(local.fileno())
        if not stat.S_ISREG(before.st_mode) or before.st_size == 0:
            raise ValueError('The local archive is empty or not an ordinary file.')
        local_hash = hashlib.file_digest(local, 'sha256').digest()
        if _identity(before) != _identity(os.fstat(local.fileno())):
            raise ValueError('The local archive changed during verification.')
        process = subprocess.Popen([*rclone_command, 'cat', '--config', str(config), '--', remote],
                                   stdout=subprocess.PIPE, stderr=subprocess.DEVNULL)
        remote_hash = hashlib.sha256()
        size = 0
        try:
            with process.stdout:
                while chunk := process.stdout.read(1024 * 1024):
                    size += len(chunk)
                    if size > before.st_size:
                        raise ValueError('The remote archive does not match the local archive.')
                    remote_hash.update(chunk)
            status = process.wait(timeout=600)
        except BaseException:
            try:
                process.kill()
            except ProcessLookupError:
                pass
            process.wait()
            raise
        if status:
            raise RuntimeError('The remote archive could not be read.')
        if (archive.is_symlink() or _identity(before) != _identity(os.fstat(local.fileno()))
                or _identity(before) != _identity(archive.stat())):
            raise ValueError('The local archive changed during verification.')
        if size != before.st_size or remote_hash.digest() != local_hash:
            raise ValueError('The remote archive does not match the local archive.')
    return local_hash.hex()
