"""Compose a retained encrypted backup and immutable remote verification.

The caller must first create and check a fresh restricted database restore, validate trusted
paths, credentials, recipient and capacity, and hold the Planner deployment lock. This module
does not stop services, create a database backup, restore a database, or delete any files.
"""
import hashlib
import json
import os
import re
import stat
import subprocess
from pathlib import Path


def _hash(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def _write_new(path, content):
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | getattr(os, 'O_NOFOLLOW', 0), 0o600)
    with os.fdopen(fd, 'w', encoding='utf-8') as stream:
        stream.write(content)


def finish_retained_backup(*, raw, output_dir, archive_name, recipient, config, remote_base,
                           etc, state, release, schema, inventory, archive_builder, remote_verifier,
                           age_command=('/usr/bin/age',), rclone_command=('/usr/bin/rclone',),
                           validate_sources=None):
    """Encrypt and upload a checked snapshot, then verify its remote bytes.

    Source files and every partial or completed output are retained. The remote upload uses
    rclone's immutable mode; the caller must use a new unique archive name and confirm capacity.
    """
    raw, output_dir = Path(raw), Path(output_dir)
    recipient, config = Path(recipient), Path(config)
    etc, state, release = Path(etc), Path(state), Path(release)
    if (not all(p.is_absolute() for p in (raw, output_dir, recipient, config, etc, state, release))
            or raw.is_symlink() or not raw.is_file() or raw.stat().st_size == 0
            or output_dir.is_symlink() or not output_dir.is_dir()
            or recipient.is_symlink() or not recipient.is_file()
            or config.is_symlink() or not config.is_file()
            or any(p.is_symlink() or not p.is_dir() for p in (etc, state, release))):
        raise ValueError('A required backup source or directory is missing, linked or invalid.')
    if os.name != 'nt' and stat.S_IMODE(output_dir.stat().st_mode) & 0o077:
        raise ValueError('The backup output directory is not private.')
    if not re.fullmatch(r'planner-retained-20[0-9]{6}T[0-9]{6}Z-[0-9a-f]{12}\.tar\.age', archive_name):
        raise ValueError('The backup archive name is invalid.')
    if not isinstance(schema, str) or not re.fullmatch(r'[0-9a-f]{64}', schema):
        raise ValueError('The source schema fingerprint is invalid.')
    if (not isinstance(inventory, dict) or not inventory or
            any(not isinstance(k, str) or not k or type(v) is not int or v < 0 for k, v in inventory.items())):
        raise ValueError('The restored database inventory is invalid.')
    if not isinstance(remote_base, str) or not remote_base or any(ord(c) < 32 or ord(c) == 127 for c in remote_base):
        raise ValueError('The remote backup destination is invalid.')
    metadata = output_dir / 'metadata.json'
    inventory_file = output_dir / 'inventory.json'
    archive = output_dir / archive_name
    receipt = output_dir / 'receipt.json'
    if any(os.path.lexists(path) for path in (metadata, inventory_file, archive, receipt)):
        raise ValueError('A backup output already exists.')
    raw_hash = _hash(raw)
    _write_new(metadata, json.dumps({'schema': schema, 'databaseSha256': raw_hash,
                                     'inventory': inventory}, sort_keys=True))
    _write_new(inventory_file, json.dumps(inventory, sort_keys=True))
    digest = archive_builder(archive, recipient, [(raw, 'database/PlannerDb.bak'),
        (metadata, 'database/metadata.json'), (inventory_file, 'database/inventory.json'),
        (etc, 'etc/planner'), (state, 'var/lib/planner'),
        (release, 'release')], age_command=age_command)
    if _hash(raw) != raw_hash:
        raise ValueError('The source database backup changed during archive creation.')
    if validate_sources is not None and not validate_sources():
        raise ValueError('A backup source changed during archive creation.')
    remote = remote_base.rstrip('/') + '/' + archive_name
    result = subprocess.run([*rclone_command, 'copyto', '--config', str(config), '--immutable', '--', str(archive), remote],
                            stdout=subprocess.PIPE, stderr=subprocess.PIPE, timeout=1200)
    if result.returncode:
        raise RuntimeError('The encrypted backup upload failed; retain all files.')
    verified = remote_verifier(archive, remote, config, rclone_command=rclone_command)
    if verified != digest:
        raise ValueError('The remote backup verification did not match.')
    _write_new(receipt, json.dumps({'archive': archive_name, 'archiveSha256': digest,
                                    'databaseSha256': raw_hash, 'schema': schema}, sort_keys=True))
    return {'archive': str(archive), 'archiveSha256': digest, 'databaseSha256': raw_hash}
