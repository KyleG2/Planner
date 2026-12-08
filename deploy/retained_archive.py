"""Build a new encrypted backup archive without plaintext staging or file deletion.

This is a building block, not a complete backup or deployment command. The caller must verify
the backup, paths, permissions, disk space and remote destination before using it.
"""
import hashlib
import os
import stat
import subprocess
import tarfile
from pathlib import Path, PurePosixPath


def safe_archive_name(name):
    path = PurePosixPath(name)
    if (not name or path.is_absolute() or '..' in path.parts or '\\' in name
            or str(path) != name or name == '.'):
        raise ValueError('An archive entry name is unsafe.')
    return name


def _safe_member(info):
    safe_archive_name(info.name)
    if not (info.isfile() or info.isdir()):
        raise ValueError('Archive sources cannot contain links or special files.')
    return info


def encrypted_archive(output, recipient_file, entries, *, age_command=('/usr/bin/age',)):
    """Stream a gzip tar to age; retain any incomplete encrypted output on failure.

    `entries` is an iterable of (existing absolute source path, relative archive name).
    This function does not upload or delete anything and never creates a plaintext tar file.
    The caller must ensure source directories are trusted and not being changed concurrently.
    """
    output = Path(output)
    recipient_file = Path(recipient_file)
    if not output.is_absolute() or not recipient_file.is_absolute() or not age_command:
        raise ValueError('Use absolute archive and recipient paths and an age command.')
    if output.parent.is_symlink() or not output.parent.is_dir():
        raise ValueError('The archive directory is missing or linked.')
    if recipient_file.is_symlink() or not recipient_file.is_file():
        raise ValueError('The recipient file is missing or linked.')
    prepared = []
    seen = set()
    for source, name in entries:
        source = Path(source)
        safe_archive_name(name)
        if not source.is_absolute() or source.is_symlink() or not (source.is_file() or source.is_dir()):
            raise ValueError('An archive source is missing, linked or not an ordinary file or directory.')
        if name in seen or any(name.startswith(previous + '/') or previous.startswith(name + '/') for previous in seen):
            raise ValueError('Archive entry names overlap.')
        seen.add(name)
        prepared.append((source, name))
    if not prepared:
        raise ValueError('An archive must contain at least one source.')
    flags = os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, 'O_NOFOLLOW', 0)
    fd = os.open(output, flags, 0o600)
    process = None
    try:
        with os.fdopen(fd, 'wb') as encrypted:
            if os.name != 'nt':
                os.fchmod(encrypted.fileno(), 0o600)
                if stat.S_IMODE(os.fstat(encrypted.fileno()).st_mode) != 0o600:
                    raise ValueError('The output archive is not private.')
            process = subprocess.Popen([*age_command, '-R', str(recipient_file)],
                                       stdin=subprocess.PIPE, stdout=encrypted, stderr=subprocess.DEVNULL)
            try:
                with process.stdin:
                    with tarfile.open(fileobj=process.stdin, mode='w|gz', dereference=False) as archive:
                        for source, name in prepared:
                            archive.add(source, arcname=name, recursive=True, filter=_safe_member)
                status = process.wait(timeout=600)
            except BaseException:
                try:
                    process.kill()
                except ProcessLookupError:
                    pass
                process.wait()
                raise
            if status:
                raise RuntimeError('Archive encryption failed; retain the partial output.')
            encrypted.flush()
            os.fsync(encrypted.fileno())
    except BaseException:
        # Never remove or replace a partial output. It may be needed for investigation.
        raise
    with output.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()
