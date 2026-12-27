"""Fresh, retained backup for the reviewed legacy and current personal schemas.

The caller must hold the deployment lock and stop personal services before migration.
Only explicitly reviewed schema fingerprints are accepted. No migration, release switch,
timer change or cleanup is performed here. The archive contains private account data and
credentials: the caller must authorize its off-server destination.
"""
import datetime as dt
import hashlib
import json
import os
import re
import secrets
import shutil
import stat
import subprocess
from pathlib import Path

LEGACY_SCHEMA = 'c6c2526b5bfea9d434787abf82d79d2fe954d221cd06dedde4ed59c9a19577c5'
LEGACY_RELEASE = Path('/opt/planner/releases/planner-day-plan-review-20261011')
CURRENT_SCHEMA = 'c25f054f5571261bc6753a01e37e3398115170c30f3ee60dc60f399c3391d5c1'


SCHEDULING_SCHEMA = 'e26ccf93b12f43d7e6261455460844c81ee3caddba37eb47ea0c9e602bd305c2'
SCHEDULING_SOURCE = Path('/opt/planner/releases/planner-personal-static-assets-20261209-v1')


def snapshot_sources(paths):
    """Detect modified, added, removed or linked archive inputs during creation."""
    snapshot = {}
    for root in paths:
        root = Path(root)
        if root.is_symlink() or not root.is_dir():
            raise ValueError('A backup source is missing or linked.')
        for path in (root, *root.rglob('*')):
            info = path.lstat()
            if not (stat.S_ISREG(info.st_mode) or stat.S_ISDIR(info.st_mode)):
                raise ValueError('A backup source contains a link or special file.')
            digest = None
            if stat.S_ISREG(info.st_mode):
                with path.open('rb') as stream:
                    digest = hashlib.file_digest(stream, 'sha256').hexdigest()
            snapshot[str(path)] = (info.st_mode, info.st_uid, info.st_gid, info.st_size,
                                   info.st_mtime_ns, info.st_ino, digest)
    return snapshot


def run_integrity(command, environment):
    result = subprocess.run(command, env=environment, stdout=subprocess.PIPE,
                            stderr=subprocess.PIPE, timeout=1200)
    if result.returncode:
        raise RuntimeError('The restored backup failed its integrity checks; retain all files.')
    try:
        inventory = json.loads(result.stdout)
    except (ValueError, UnicodeDecodeError):
        raise RuntimeError('The restored backup inventory could not be read.') from None
    if not isinstance(inventory, dict) or not inventory or any(
        not isinstance(k, str) or not k or type(v) is not int or v < 0 for k, v in inventory.items()
    ):
        raise RuntimeError('The restored backup inventory is invalid.')
    return inventory


def make_backup(*, release, current, etc, state, backups, remote, verify_release,
                restore, integrity, finish, snapshot=snapshot_sources,
                source_release=None, source_schema=LEGACY_SCHEMA, preflight=None):
    """Sequence fresh snapshot, restore integrity, encryption, upload and verification.

    Dependencies are supplied by the server adapter so the full sequence can also be
    exercised against fictional data. No previous backup can be supplied or reused.
    """
    release, current, etc, state, backups = map(Path, (release, current, etc, state, backups))
    source_release = Path(source_release) if source_release is not None else LEGACY_RELEASE
    if source_schema not in (LEGACY_SCHEMA, CURRENT_SCHEMA, SCHEDULING_SCHEMA):
        raise RuntimeError('The source schema has not been reviewed for retained backups.')
    if not current.is_symlink() or current.resolve() != source_release:
        raise RuntimeError('The personal release has changed; stop before upgrading.')
    if verify_release(current).get('schema') != source_schema:
        raise RuntimeError('The personal schema is not the reviewed backup schema.')
    required = ('retained-restore/Planner.RehearsalRestore.dll',
                'retained-integrity/Planner.RehearsalIntegrity.dll',
                'ops/retained_preupgrade.py', 'ops/retained_archive.py',
                'ops/retained_backup_verify.py', 'ops/retained_backup_finish.py',
                'ops/run_copy_rehearsal.py')
    manifest = verify_release(release)
    if any(name not in manifest.get('files', {}) for name in required):
        raise RuntimeError('The release lacks the retaining backup tools.')
    if not re.fullmatch(r'[A-Za-z0-9_-]+:[A-Za-z0-9_./-]+', remote or '') or '..' in remote.split(':', 1)[1].split('/'):
        raise RuntimeError('The configured off-server backup destination is invalid.')
    if backups.is_symlink() or not backups.is_dir():
        raise RuntimeError('The local backup directory is missing or linked.')
    info = backups.stat()
    if os.name != 'nt' and (info.st_uid != 0 or info.st_mode & 0o077):
        raise RuntimeError('The local backup directory is not private.')
    backup, target = restore(release)
    inventory = integrity(release, target)
    # rclone can refresh its OAuth token and rewrite /etc/planner/rclone.conf.
    # Do this before taking the protected source snapshot; otherwise a routine
    # token refresh causes the archive consistency check to fail every night.
    if preflight is not None:
        preflight(raw=backup, etc=etc, state=state, release=source_release,
                  output_dir=backups, config=etc / 'rclone.conf', remote_base=remote)
    inputs = (etc, state, source_release)
    before = snapshot(inputs)
    name = 'planner-retained-' + dt.datetime.now(dt.timezone.utc).strftime('%Y%m%dT%H%M%SZ') + '-' + secrets.token_hex(6)
    output = backups / name
    output.mkdir(mode=0o700)
    result = finish(raw=backup, output_dir=output, archive_name=name + '.tar.age',
                    recipient=etc / 'backup-recipient.txt', config=etc / 'rclone.conf',
                    remote_base=remote, etc=etc, state=state, release=source_release,
                    schema=source_schema, inventory=inventory,
                    validate_sources=lambda: snapshot(inputs) == before)
    archive = output / (name + '.tar.age')
    receipt_path = output / 'receipt.json'
    if (not isinstance(result, dict) or result.get('archive') != str(archive)
            or archive.is_symlink() or not archive.is_file()
            or receipt_path.is_symlink() or not receipt_path.is_file()):
        raise RuntimeError('The retained backup did not produce a verified receipt.')
    with archive.open('rb') as stream:
        archive_hash = hashlib.file_digest(stream, 'sha256').hexdigest()
    with Path(backup).open('rb') as stream:
        raw_hash = hashlib.file_digest(stream, 'sha256').hexdigest()
    receipt = json.loads(receipt_path.read_text())
    if (result.get('archiveSha256') != archive_hash or result.get('databaseSha256') != raw_hash
            or receipt != {'archive': archive.name, 'archiveSha256': archive_hash,
                           'databaseSha256': raw_hash, 'schema': source_schema}):
        raise RuntimeError('The retained backup receipt or local files do not match.')
    return result


def production_backup(release, server, *, require_stopped=True):
    """Create a fresh backup and restore; only call under the deployment lock."""
    import pwd
    import run_copy_rehearsal as rehearsal
    from retained_archive import encrypted_archive
    from retained_backup_finish import finish_retained_backup
    from retained_backup_verify import verify_remote_archive

    if require_stopped:
        for service in ('planner-web', 'planner-api'):
            if subprocess.run(['systemctl', 'is-active', '--quiet', service], timeout=10).returncode == 0:
                raise RuntimeError('The personal services must be stopped before backing up.')
    if subprocess.run(['systemctl', 'is-active', '--quiet', 'mssql-server'], timeout=10).returncode:
        raise RuntimeError('SQL Server is not active.')
    config = server.read_config()
    current = server.INSTALL / 'current'
    if not current.is_symlink():
        raise RuntimeError('The current release pointer is missing or invalid.')
    source_release = current.resolve()
    if source_release.parent != server.INSTALL / 'releases' or source_release.is_symlink():
        raise RuntimeError('The current release is outside the trusted release directory.')
    source_schema = server.verify_release(source_release).get('schema')
    if require_stopped and (source_release, source_schema, server.verify_release(release).get('schema')) not in (
            (LEGACY_RELEASE, LEGACY_SCHEMA, CURRENT_SCHEMA),
            (SCHEDULING_SOURCE, CURRENT_SCHEMA, SCHEDULING_SCHEMA)):
        raise RuntimeError('The source is not the reviewed pre-upgrade release.')
    if source_schema not in (LEGACY_SCHEMA, CURRENT_SCHEMA, SCHEDULING_SCHEMA):
        raise RuntimeError('The source schema has not been reviewed for retained backups.')
    environment = rehearsal.admin_environment()
    for key in list(environment):
        if key.upper().startswith(('DOTNET_', 'COMPLUS_', 'COREHOST_', 'LD_')):
            environment.pop(key)
    environment['DOTNET_CLI_TELEMETRY_OPTOUT'] = '1'

    def restore(new_release):
        target, backup_dir, data_dir = rehearsal.create_rehearsal_directories(pwd.getpwnam('mssql'))
        rehearsal.run_tool(['/usr/bin/dotnet', str(new_release / 'retained-restore/Planner.RehearsalRestore.dll'),
                            'PlannerDb', target, str(backup_dir), str(data_dir)], environment)
        return backup_dir / 'rehearsal-source.bak', target

    def integrity(new_release, target):
        return run_integrity(['/usr/bin/dotnet', str(new_release / 'retained-integrity/Planner.RehearsalIntegrity.dll'),
                              target, '--current-inventory' if source_schema in (CURRENT_SCHEMA, SCHEDULING_SCHEMA) else '--inventory'], environment)

    def preflight(**arguments):
        # Reserve room for the uncompressed inputs plus normal service operation.
        raw_size = arguments['raw'].stat().st_size
        inputs_size = sum(path.stat().st_size for root in (arguments['etc'], arguments['state'], arguments['release'])
                          for path in root.rglob('*') if path.is_file() and not path.is_symlink())
        estimated = raw_size + inputs_size
        if shutil.disk_usage(arguments['output_dir']).free < estimated + 2 * 1024**3:
            raise RuntimeError('Insufficient local space for the retained archive and reserve.')
        try:
            capacity = subprocess.run(['/usr/bin/rclone', 'about', '--json', '--config', str(arguments['config']),
                                       '--', arguments['remote_base']], stdout=subprocess.PIPE,
                                      stderr=subprocess.PIPE, timeout=60)
            available = json.loads(capacity.stdout).get('free') if capacity.returncode == 0 else None
        except (OSError, ValueError, subprocess.TimeoutExpired):
            raise RuntimeError('The off-server backup capacity could not be verified.') from None
        if type(available) is not int or available < estimated:
            raise RuntimeError('The off-server backup has insufficient or unknown free space.')

    def finish(**arguments):
        return finish_retained_backup(**arguments, archive_builder=encrypted_archive,
                                      remote_verifier=verify_remote_archive)

    return make_backup(release=release, current=current, etc=server.ETC,
                       state=server.STATE, backups=server.BACKUPS, remote=config.get('backupRemote'),
                       verify_release=server.verify_release, restore=restore, integrity=integrity, finish=finish,
                       source_release=source_release, source_schema=source_schema, preflight=preflight)
