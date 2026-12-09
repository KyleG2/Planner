#!/usr/bin/env python3
"""Verify and stage the reviewed personal upgrade; do not modify running services."""
import hashlib
import json
import os
import shutil
import tarfile
from pathlib import Path, PurePosixPath

NAME = 'planner-personal-retained-20261208-review3'
TARGET = Path('/opt/planner-personal-upgrade-stage-20261208-review3')
ARCHIVE_HASH = 'cfc93dfc77db5d0b41a6c455b0f86a0274d8878b2af50352dd63939300788941'
MANIFEST_HASH = '110beafc44a3b0115c0c8c7c22478c49d6ac3da5c2db5a4a06d1ee69c37ef777'
MIGRATION_HASH = 'ea686e18144ad41bc2709ee9d622b2642567ccdf2dd44c274e46b8f2d06657a7'
SCHEMA = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'


def digest(path):
    with path.open('rb') as stream:
        return hashlib.file_digest(stream, 'sha256').hexdigest()


def copy_checked(source, destination, expected):
    if source.is_symlink() or not source.is_file():
        raise ValueError('A staged upload is missing or linked.')
    with source.open('rb') as incoming, destination.open('xb') as outgoing:
        shutil.copyfileobj(incoming, outgoing)
    if digest(destination) != expected:
        raise ValueError('An uploaded file checksum does not match.')


def main():
    if os.geteuid() != 0:
        raise ValueError('Run as root.')
    parent = TARGET.parent
    if parent.is_symlink() or parent.stat().st_uid != 0 or parent.stat().st_mode & 0o022:
        raise ValueError('The staging parent is unsafe.')
    if os.path.lexists(TARGET):
        raise ValueError('The staging directory already exists; inspect it before retrying.')
    os.umask(0o077)
    TARGET.mkdir(mode=0o700)
    archive_path = TARGET / 'upload.tar.gz'
    migration = TARGET / 'reviewed-migration.sql'
    copy_checked(Path('/home/ubuntu') / (NAME + '.tar.gz'), archive_path, ARCHIVE_HASH)
    copy_checked(Path('/home/ubuntu/planner-personal-upgrade-candidate-20261208-v1.sql'), migration, MIGRATION_HASH)
    with tarfile.open(archive_path, 'r:gz') as archive:
        members = archive.getmembers()
        if len(members) > 2000:
            raise ValueError('The release archive has too many entries.')
        actual = {}
        seen = set()
        for member in members:
            path = PurePosixPath(member.name)
            normalized = member.name.rstrip('/')
            if (path.is_absolute() or not path.parts or path.parts[0] != NAME or '..' in path.parts
                    or '\\' in member.name or str(path) != normalized or normalized in seen
                    or not (member.isfile() or member.isdir()) or member.size > 256 * 1024 * 1024):
                raise ValueError('The release archive contains an unsafe entry.')
            seen.add(normalized)
            if member.isfile():
                relative = '/'.join(path.parts[1:])
                with archive.extractfile(member) as stream:
                    actual[relative] = hashlib.file_digest(stream, 'sha256').hexdigest()
        manifest_bytes = archive.extractfile(NAME + '/release.json').read()
        if hashlib.sha256(manifest_bytes).hexdigest() != MANIFEST_HASH:
            raise ValueError('The release manifest does not match.')
        manifest = json.loads(manifest_bytes)
        if manifest.get('release') != NAME or manifest.get('schema') != SCHEMA:
            raise ValueError('The release identity or schema does not match.')
        actual.pop('release.json', None)
        if actual != manifest.get('files'):
            raise ValueError('The release archive files do not match the manifest.')
        for member in members:
            destination = TARGET.joinpath(*PurePosixPath(member.name).parts)
            if member.isdir():
                destination.mkdir(parents=True, exist_ok=True, mode=0o700)
            else:
                destination.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
                with archive.extractfile(member) as incoming, destination.open('xb') as outgoing:
                    shutil.copyfileobj(incoming, outgoing)
    release = TARGET / NAME
    for relative, expected in manifest['files'].items():
        if digest(release / relative) != expected:
            raise ValueError('An extracted file checksum does not match.')
    if digest(release / 'release.json') != MANIFEST_HASH or digest(migration) != MIGRATION_HASH:
        raise ValueError('The staged manifest or migration changed.')
    print('Verified and privately staged', len(actual), 'release files and the reviewed migration.')
    print('No service, live configuration or database was changed.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, KeyError, tarfile.TarError):
        print('Staging failed; retain all staged files and inspect the cause.')
        raise SystemExit(1)
