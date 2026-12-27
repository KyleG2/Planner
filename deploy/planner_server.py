#!/usr/bin/env python3
"""Planner's administrator-only Ubuntu 24.04 deployment tool. No third-party Python packages.

Run with sudo on a dedicated VPS. Never use this on the development PC.
Configuration is JSON, never sourced as shell code. Secrets never appear in command arguments.
"""
import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import platform
import re
import secrets
import shutil
import ssl
import stat
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.request

# Release directories are checksum-verified immutable inputs. Importing the
# backup helpers must not create __pycache__ files inside a release.
sys.dont_write_bytecode = True

ETC = Path('/etc/planner')
STATE = Path('/var/lib/planner')
INSTALL = Path('/opt/planner')
BACKUPS = Path('/var/backups/planner')
SQL_BACKUPS = Path('/var/opt/mssql/backup/planner')


def run(*arguments, env=None, capture=False):
    # No shell expansion; do not print arguments or child environments on error.
    result = subprocess.run([str(a) for a in arguments], env=env, text=True,
                            stdout=subprocess.PIPE if capture else None,
                            stderr=subprocess.PIPE if capture else None)
    if result.returncode:
        raise RuntimeError(f'{Path(arguments[0]).name} failed (exit {result.returncode}). Review its service logs or configuration.')
    return result.stdout.strip() if capture else None


def folder(path, mode=0o750, owner='root', group='root'):
    path.mkdir(parents=True, exist_ok=True)
    path.chmod(mode)
    shutil.chown(path, owner, group)


def put(path, content, mode=0o600, owner='root', group='root'):
    # Atomic replacement prevents a reboot from leaving a half-written secret.
    temporary = path.with_name(path.name + '.new')
    with open(temporary, 'x', encoding='utf-8', newline='\n') as stream:
        stream.write(content)
    temporary.chmod(mode)
    shutil.chown(temporary, owner, group)
    if os.path.lexists(path):
        if path.is_symlink() or not path.is_file():
            raise RuntimeError('An existing configuration or state file is unsafe.')
        # Keep the previous inode before the atomic replacement. The hidden name
        # remains in the same protected directory with the original permissions.
        history = path.with_name('.' + path.name + '.retained-' + secrets.token_hex(16))
        os.link(path, history, follow_symlinks=False)
    temporary.replace(path)


def read_config():
    return json.loads((ETC / 'administrator.json').read_text())


def save_config(config):
    put(ETC / 'administrator.json', json.dumps(config, indent=2))


def sql_connection(user, password, database='PlannerDb'):
    # SqlClient quoted values escape quotation marks by doubling them.
    quoted = '"' + password.replace('"', '""') + '"'
    return f'Server=tcp:localhost,1433;Database={database};User ID={user};Password={quoted};Encrypt=True;TrustServerCertificate=False;Connect Timeout=20'


def database(action, *arguments, release=None, capture=False):
    config = read_config()
    env = dict(os.environ, PLANNER_ADMIN_CONNECTION=sql_connection('sa', config['saPassword'], 'master'),
               PLANNER_DATABASE='PlannerDb', PLANNER_WEB_PASSWORD=config['webPassword'],
               PLANNER_API_PASSWORD=config['apiPassword'])
    tool = (release or INSTALL / 'current') / 'maintenance/Planner.Deployment.dll'
    return run('/usr/bin/dotnet', tool, action, *arguments, env=env, capture=capture)


def download(url, path):
    # Only fixed official repository URLs are supplied by bootstrap below.
    with urllib.request.urlopen(url, timeout=60) as response:
        path.write_bytes(response.read())
    path.chmod(0o644)


def bootstrap():
    system = dict(line.split('=', 1) for line in Path('/etc/os-release').read_text().splitlines() if '=' in line)
    if system.get('ID', '').strip('"') != 'ubuntu' or system.get('VERSION_ID', '').strip('"') != '24.04' or platform.machine() != 'x86_64':
        raise RuntimeError('This package targets Ubuntu 24.04 LTS on an x64 VPS.')
    folder(ETC, 0o755)
    if not (ETC / 'administrator.json').exists():
        if Path('/var/opt/mssql/data/master.mdf').exists():
            raise RuntimeError('SQL Server already contains data. This bootstrap is for a new dedicated VPS; it will not adopt or reset an existing server.')
        save_config({'saPassword': secrets.token_urlsafe(36) + 'Aa1!',
                     'webPassword': secrets.token_urlsafe(36) + 'Bb2!',
                     'apiPassword': secrets.token_urlsafe(36) + 'Cc3!'})
    run('apt-get', 'update')
    run('apt-get', 'install', '-y', 'ca-certificates', 'curl', 'gnupg', 'openssl', 'age', 'rclone',
        'ufw', 'unattended-upgrades', 'aspnetcore-runtime-10.0')
    # Keep initial SSH access until Tailscale has been tested in a second terminal.
    # Also restrict public SSH at the provider firewall to your PC's current IP.
    run('ufw', 'default', 'deny', 'incoming')
    run('ufw', 'default', 'allow', 'outgoing')
    run('ufw', 'allow', '22/tcp')
    run('ufw', '--force', 'enable')
    with tempfile.TemporaryDirectory(prefix='planner-repo-') as temporary:
        key = Path(temporary) / 'microsoft.asc'
        download('https://packages.microsoft.com/keys/microsoft.asc', key)
        run('gpg', '--batch', '--yes', '--dearmor', '--output', '/usr/share/keyrings/planner-microsoft.gpg', key)
    Path('/usr/share/keyrings/planner-microsoft.gpg').chmod(0o644)
    put(Path('/etc/apt/sources.list.d/planner-mssql.list'),
        'deb [arch=amd64 signed-by=/usr/share/keyrings/planner-microsoft.gpg] https://packages.microsoft.com/ubuntu/24.04/mssql-server-2025 noble main\n', 0o644)
    download('https://pkgs.tailscale.com/stable/ubuntu/noble.noarmor.gpg', Path('/usr/share/keyrings/tailscale-archive-keyring.gpg'))
    download('https://pkgs.tailscale.com/stable/ubuntu/noble.tailscale-keyring.list', Path('/etc/apt/sources.list.d/tailscale.list'))
    run('apt-get', 'update')
    run('apt-get', 'install', '-y', 'mssql-server', 'tailscale')
    # SQL 2025 CU1+ is required on Ubuntu 24.04; the repository supplies supported updates.
    if not Path('/var/opt/mssql/data/master.mdf').exists():
        env = dict(os.environ, ACCEPT_EULA='Y', MSSQL_PID='Express', MSSQL_SA_PASSWORD=read_config()['saPassword'])
        run('/opt/mssql/bin/mssql-conf', '-n', 'setup', env=env)
    for user in ('planner-web', 'planner-api'):
        if subprocess.run(['id', user], stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL).returncode:
            run('useradd', '--system', '--user-group', '--no-create-home', '--shell', '/usr/sbin/nologin', user)
    run('groupadd', '--force', '--system', 'planner-keys')
    for user in ('planner-web', 'planner-api'):
        run('usermod', '-aG', 'planner-keys', user)
    folder(STATE, 0o755)
    folder(STATE / 'keys', 0o2770, group='planner-keys')
    folder(INSTALL, 0o755)
    folder(INSTALL / 'releases', 0o755)
    folder(BACKUPS, 0o700)
    # Bootstrap uses umask 077: implicit parent creation would leave this
    # directory root-only, preventing mssql from reaching its backup files.
    folder(SQL_BACKUPS.parent, 0o750, group='mssql')
    folder(SQL_BACKUPS, 0o700, 'mssql', 'mssql')
    certificates()
    for name, value in [('network.ipaddress', '127.0.0.1'), ('network.tcpport', '1433'),
                        ('network.tlscert', '/var/opt/mssql/planner-tls/server.crt'),
                        ('network.tlskey', '/var/opt/mssql/planner-tls/server.key'),
                        ('network.forceencryption', '1'), ('memory.memorylimitmb', '4096')]:
        run('/opt/mssql/bin/mssql-conf', 'set', name, value)
    run('systemctl', 'enable', '--now', 'tailscaled', 'mssql-server')
    run('systemctl', 'restart', 'mssql-server')
    put(Path('/etc/apt/apt.conf.d/52planner-security'),
        'APT::Periodic::Update-Package-Lists "1";\nAPT::Periodic::Unattended-Upgrade "1";\nUnattended-Upgrade::Automatic-Reboot "false";\n', 0o644)
    print('Server prerequisites installed. Continue with Tailscale login, device access rules and configure, as described in DEPLOYMENT.md.')


def certificates(renew=False):
    ca = ETC / 'ca'
    folder(ca, 0o700)
    if not (ca / 'root.crt').exists():
        run('openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-days', '3650',
            '-subj', '/CN=Planner private local CA', '-addext', 'basicConstraints=critical,CA:TRUE',
            '-addext', 'keyUsage=critical,keyCertSign,cRLSign', '-keyout', ca / 'root.key', '-out', ca / 'root.crt', capture=True)
        (ca / 'root.key').chmod(0o600)
    shutil.copyfile(ca / 'root.crt', '/usr/local/share/ca-certificates/planner-local.crt')
    Path('/usr/local/share/ca-certificates/planner-local.crt').chmod(0o644)
    run('update-ca-certificates', capture=True)
    changed = False
    for target, group in [(ETC / 'api-tls', 'planner-api'), (Path('/var/opt/mssql/planner-tls'), 'mssql')]:
        folder(target, 0o750, group=group)
        cert = target / 'server.crt'
        if cert.exists():
            if not renew or subprocess.run(['openssl', 'x509', '-checkend', str(30*86400), '-noout', '-in', str(cert)], stdout=subprocess.DEVNULL).returncode == 0:
                continue
        with tempfile.TemporaryDirectory(prefix='planner-cert-', dir=ca) as temporary:
            temp = Path(temporary)
            run('openssl', 'req', '-new', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-subj', '/CN=localhost',
                '-keyout', temp / 'server.key', '-out', temp / 'server.csr', capture=True)
            (temp / 'extensions').write_text('subjectAltName=DNS:localhost,IP:127.0.0.1\nextendedKeyUsage=serverAuth\nkeyUsage=critical,digitalSignature,keyEncipherment\nbasicConstraints=critical,CA:FALSE\n')
            run('openssl', 'x509', '-req', '-in', temp / 'server.csr', '-CA', ca / 'root.crt', '-CAkey', ca / 'root.key',
                '-CAcreateserial', '-days', '365', '-sha256', '-extfile', temp / 'extensions', '-out', temp / 'server.crt', capture=True)
            for name in ('server.key', 'server.crt'):
                put(target / name, (temp / name).read_text(), 0o600 if group == 'mssql' else 0o640,
                    owner='mssql' if group == 'mssql' else 'root', group=group)
        changed = True
    keys = ETC / 'login-keys'
    folder(keys, 0o750, group='planner-keys')
    if not (keys / 'protection.crt').exists():
        run('openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-days', '3650',
            '-subj', '/CN=Planner login key encryption', '-keyout', keys / 'protection.key', '-out', keys / 'protection.crt', capture=True)
        for path in keys.iterdir():
            path.chmod(0o640); shutil.chown(path, 'root', 'planner-keys')
    if renew and changed:
        run('systemctl', 'stop', 'planner-web', 'planner-api')
        run('systemctl', 'restart', 'mssql-server')
        run('systemctl', 'start', 'planner-api', 'planner-web')
        health()
    if renew:
        # Long-lived CA/login wrapping keys require planned rotation, not silent replacement.
        for cert in (ca / 'root.crt', keys / 'protection.crt'):
            if subprocess.run(['openssl', 'x509', '-checkend', str(180*86400), '-noout', '-in', str(cert)], stdout=subprocess.DEVNULL).returncode:
                raise RuntimeError('A long-lived certificate needs planned rotation. See the deployment guide; keep old login decryption keys.')
        print('Certificate check completed.')


def configure(hostname, recipient_file, remote):
    hostname = hostname.lower().rstrip('.')
    if not re.fullmatch(r'[a-z0-9-]+\.[a-z0-9-]+\.ts\.net', hostname):
        raise RuntimeError('Use this server’s full Tailscale DNS name, ending .ts.net.')
    actual = json.loads(run('tailscale', 'status', '--json', capture=True))['Self']['DNSName'].rstrip('.').lower()
    if hostname != actual:
        raise RuntimeError('That hostname does not match this Tailscale server.')
    recipient = recipient_file.read_text().strip()
    if not re.fullmatch(r'age1[0-9a-z]{58}', recipient):
        raise RuntimeError('Provide a file containing one age public recipient, not the private recovery key.')
    if not re.fullmatch(r'[A-Za-z0-9_-]+:[A-Za-z0-9_./-]+', remote) or '..' in remote.split(':', 1)[1].split('/'):
        raise RuntimeError('Use an rclone destination such as personal:PlannerBackups with simple letters, numbers and slashes.')
    if not (ETC / 'rclone.conf').exists():
        raise RuntimeError('Configure rclone first, using /etc/planner/rclone.conf. Backups need an off-server destination.')
    (ETC / 'rclone.conf').chmod(0o600)
    config = read_config(); config.update(hostname=hostname, backupRemote=remote); save_config(config)
    put(ETC / 'backup-recipient.txt', recipient + '\n', 0o644)
    identity = {'KeyRingPath': str(STATE / 'keys'), 'CertificatePath': str(ETC / 'login-keys/protection.crt'),
                'CertificateKeyPath': str(ETC / 'login-keys/protection.key')}
    for name, user in [('web', 'PlannerWeb'), ('api', 'PlannerApi')]:
        data = {'AllowedHosts': hostname if name == 'web' else '127.0.0.1;localhost',
                'PlannerIdentity': identity,
                'ConnectionStrings': {'PlannerDb': sql_connection(user, config[name+'Password'])},
                'Logging': {'LogLevel': {'Default': 'Information', 'Microsoft.AspNetCore': 'Warning',
                                        'System.Net.Http.HttpClient': 'Warning', 'Microsoft.EntityFrameworkCore.Database.Command': 'Warning'}}}
        if name == 'web':
            data.update(PlannerHosting={'BehindTailscale': True}, PlannerApi={'BaseUrl': 'https://127.0.0.1:7443/'},
                        Kestrel={'Endpoints': {'Http': {'Url': 'http://127.0.0.1:5080'}}}, HttpsRedirection={'HttpsPort': 443})
        else:
            data['Kestrel'] = {'Endpoints': {'Https': {'Url': 'https://127.0.0.1:7443', 'Certificate':
                {'Path': str(ETC / 'api-tls/server.crt'), 'KeyPath': str(ETC / 'api-tls/server.key')}}}}
        put(ETC / f'{name}.json', json.dumps(data, indent=2), 0o640, group='planner-'+name)
    print('Private production configuration saved. It is outside the releases and readable only by the relevant service.')


def verify_release(source):
    source = source.resolve()
    manifest = json.loads((source / 'release.json').read_text(encoding='utf-8-sig'))
    if not re.fullmatch(r'planner-[A-Za-z0-9-]{1,64}', manifest.get('release', '')) or not re.fullmatch('[0-9a-f]{64}', manifest.get('schema', '')):
        raise RuntimeError('Invalid release manifest.')
    if manifest.get('target') != 'ubuntu-24.04-x64' or manifest.get('runtime') != 'aspnetcore-10.0':
        raise RuntimeError('Unsupported release target.')
    expected = manifest['files']
    for relative, digest in expected.items():
        path = PurePosixPath(relative)
        if path.is_absolute() or '..' in path.parts or '\\' in relative or not re.fullmatch('[0-9a-f]{64}', digest):
            raise RuntimeError('Unsafe path or checksum in the release manifest.')
        local = source.joinpath(*path.parts)
        if local.is_symlink() or not local.is_file() or not local.resolve().is_relative_to(source) or file_hash(local) != digest:
            raise RuntimeError('Release checksum verification failed. Upload a fresh complete release.')
    files = set()
    for path in source.rglob('*'):
        if path.is_symlink(): raise RuntimeError('Release directories cannot contain symbolic links.')
        if path.is_file(): files.add(path.relative_to(source).as_posix())
    if files != set(expected) | {'release.json'}:
        raise RuntimeError('The release contains unexpected or missing files.')
    for required in ('web/Planner App.dll', 'api/Planner.Api.dll', 'accounts/Planner.Accounts.dll',
                     'maintenance/Planner.Deployment.dll', 'ops/planner_server.py'):
        if required not in expected: raise RuntimeError('Incomplete release.')
    return manifest


def file_hash(path):
    digest = hashlib.sha256()
    with path.open('rb') as stream:
        for block in iter(lambda: stream.read(1024*1024), b''): digest.update(block)
    return digest.hexdigest()


def stage(source, manifest):
    destination = INSTALL / 'releases' / manifest['release']
    if destination.exists():
        if verify_release(destination) != manifest: raise RuntimeError('That release name already exists with different contents.')
    else:
        shutil.copytree(source, destination)
    for path in [destination, *destination.rglob('*')]:
        shutil.chown(path, 'root', 'root'); path.chmod(0o755 if path.is_dir() else 0o644)
    return destination


def switch_release(destination):
    temporary = INSTALL / 'next'
    if os.path.lexists(temporary):
        raise RuntimeError('An existing pending release link needs inspection.')
    temporary.symlink_to(destination, target_is_directory=True)
    temporary.replace(INSTALL / 'current')


def units(release):
    for path in (release / 'ops/systemd').iterdir():
        if path.suffix in ('.service', '.timer'):
            put(Path('/etc/systemd/system') / path.name, path.read_text(), 0o644)
    run('systemctl', 'daemon-reload')


def health():
    hostname = read_config()['hostname']
    urls = [('https://127.0.0.1:7443/health/live', {}),
            ('http://127.0.0.1:5080/health/live', {'Host': hostname, 'X-Forwarded-Proto': 'https'})]
    for url, headers in urls:
        for attempt in range(30):
            try:
                request = urllib.request.Request(url, headers=headers)
                with urllib.request.urlopen(request, timeout=3, context=ssl.create_default_context()) as response:
                    if response.status == 200 and response.read().decode() == 'Healthy': break
            except (OSError, ValueError): pass
            if attempt == 29: raise RuntimeError('An application did not become healthy. Review journalctl for planner-web and planner-api.')
            time.sleep(2)


def backup(release=None):
    from retained_preupgrade import production_backup
    result = production_backup(release or (INSTALL / 'current').resolve(), sys.modules[__name__],
                               require_stopped=False)
    record_retained_backup(result)
    return Path(result['archive'])


def record_retained_backup(result):
    archive = Path(result['archive'])
    put(STATE / 'last-backup.json', json.dumps({'utc': dt.datetime.now(dt.timezone.utc).isoformat(),
        'file': archive.name, 'sha256': result['archiveSha256']}))
    print('Verified encrypted backup copied off the server: ' + archive.name)


def retaining_preupgrade_backup(release):
    # The new release carries the checked backup tools; this is called only with
    # personal services stopped and the deployment lock held by main().
    from retained_preupgrade import production_backup
    result = production_backup(release, sys.modules[__name__])
    record_retained_backup(result)
    return result


def preflight_retained_migration(destination, migration, previous, manifest):
    from retained_preupgrade import LEGACY_SCHEMA, CURRENT_SCHEMA
    if previous.get('schema') == LEGACY_SCHEMA and manifest.get('schema') == CURRENT_SCHEMA:
        expected = 'ea686e18144ad41bc2709ee9d622b2642567ccdf2dd44c274e46b8f2d06657a7'
    else:
        from retained_preupgrade import SCHEDULING_SCHEMA, SCHEDULING_SOURCE
        if (previous.get('schema') != CURRENT_SCHEMA or manifest.get('schema') != SCHEDULING_SCHEMA
                or previous.get('release') != SCHEDULING_SOURCE.name
                or (INSTALL / 'current').resolve() != SCHEDULING_SOURCE):
            raise RuntimeError('This schema migration has not been reviewed for the retaining workflow.')
        expected = '70a386fe6c777731611b862fa8b7bbea9a1102ea7d32f597feb00e4b67e2a2f6'
    if migration.is_symlink() or not migration.is_file() or file_hash(migration) != expected:
        raise RuntimeError('The reviewed migration file is missing or changed.')
    if os.path.lexists(INSTALL / 'next'):
        raise RuntimeError('An existing pending release link needs inspection.')
    paths = [STATE / 'deployment.json', STATE / 'pending-migration.json', STATE / 'last-backup.json']
    unit_dir = destination / 'ops/systemd'
    if unit_dir.is_symlink() or not unit_dir.is_dir():
        raise RuntimeError('The release service definitions are missing or unsafe.')
    paths.extend(Path('/etc/systemd/system') / path.name for path in unit_dir.iterdir()
                 if path.suffix in ('.service', '.timer'))
    for path in paths:
        if os.path.lexists(path.with_name(path.name + '.new')):
            raise RuntimeError('An unfinished state or service update needs inspection.')
        if os.path.lexists(path) and (path.is_symlink() or not path.is_file()):
            raise RuntimeError('A state or service file is unsafe.')


def deploy(source, initial_backup=None, inventory=None, migration=None, resume_import=False, resume_migrated=False):
    manifest = verify_release(source)
    config = read_config()
    if not all(config.get(k) for k in ('hostname', 'backupRemote')):
        raise RuntimeError('Complete configure first.')
    destination = stage(source, manifest)
    state_path = STATE / 'deployment.json'
    previous = json.loads(state_path.read_text()) if state_path.exists() else None
    pending_path = STATE / 'pending-migration.json'
    pending = json.loads(pending_path.read_text()) if pending_path.exists() else None
    if pending and not resume_migrated:
        raise RuntimeError('A previous migration needs attention. Inspect pending-migration.json and the deployment guide before retrying; the migration will not run twice automatically.')
    if resume_migrated and (not previous or not pending or pending.get('status') != 'applied'
                           or pending.get('release') != manifest['release'] or pending.get('schema') != manifest['schema']
                           or migration or initial_backup or inventory or resume_import):
        raise RuntimeError('--resume-migrated requires the same release and a recorded successful migration, with no other import/migration options.')
    migrated = migration is not None or resume_migrated
    if previous is None:
        if initial_backup is None or inventory is None: raise RuntimeError('First installation needs --database-backup and --inventory from Export-Database.ps1.')
        if migration: raise RuntimeError('First install restores an already upgraded database; do not supply a migration.')
        copied = SQL_BACKUPS / ('incoming-' + secrets.token_hex(8) + '.bak')
        shutil.copyfile(initial_backup, copied); shutil.chown(copied, 'mssql', 'mssql'); copied.chmod(0o600)
        try:
            if not resume_import: database('restore', str(copied), release=destination)
            database('check', release=destination)
            expected = json.loads(inventory.read_text(encoding='utf-8-sig'))
            actual = json.loads(database('inventory', release=destination, capture=True))
            if expected != actual: raise RuntimeError('Restored row counts differ from the exported database. Services have not been started; investigate before continuing.')
        finally:
            copied.unlink()
    else:
        if resume_import: raise RuntimeError('--resume-import is only for an interrupted first installation.')
        if initial_backup is not None or inventory is not None: raise RuntimeError('An existing installation must not import a new initial backup.')
        changed = previous['schema'] != manifest['schema']
        if changed and migration is None and not resume_migrated: raise RuntimeError('Schema changed. Supply an explicitly reviewed migration with --migration. Nothing has been stopped or changed.')
        if not changed and migration is not None: raise RuntimeError('This release has no schema change; a migration was not expected.')
        if migration: preflight_retained_migration(destination, migration, previous, manifest)
        run('systemctl', 'stop', 'planner-web', 'planner-api')
        try:
            if migration:
                retaining_preupgrade_backup(destination)
            elif not resume_migrated:
                backup()
        except Exception:
            run('systemctl', 'start', 'planner-api', 'planner-web')
            raise
        if migration:
            pending = {'release': manifest['release'], 'schema': manifest['schema'], 'status': 'started'}
            put(pending_path, json.dumps(pending))
            try:
                database('migrate', str(migration.resolve()), release=destination)
                pending['status'] = 'applied'; put(pending_path, json.dumps(pending))
            except Exception:
                # The migration is transactional. Keep services stopped for inspection
                # if a migration did not finish; never guess at database rollback.
                raise RuntimeError('Migration failed. Services remain stopped. The pre-update backup is safe; inspect before restarting.') from None
    try:
        database('provision', release=destination)
        database('runtime-check', release=destination)
        switch_release(destination); units(destination)
        run('systemctl', 'enable', 'planner-api', 'planner-web')
        run('systemctl', 'start', 'planner-api', 'planner-web')
        health(); database('check', release=destination)
    except Exception:
        run('systemctl', 'stop', 'planner-web', 'planner-api')
        if previous and not migrated:
            old = INSTALL / 'releases' / previous['release']
            switch_release(old); units(old); run('systemctl', 'start', 'planner-api', 'planner-web')
            raise RuntimeError('The new release failed its health checks; the previous application release was restarted.') from None
        raise RuntimeError('Health checks failed. Services remain stopped; inspect logs. A migrated database is never automatically rolled back.') from None
    put(state_path, json.dumps({'release': manifest['release'], 'schema': manifest['schema'],
                               'previous': (previous.get('previous') if previous['release'] == manifest['release'] else previous['release']) if previous else None}))
    if pending_path.exists():
        history = pending_path.with_name('completed-migration-' + secrets.token_hex(16) + '.json')
        if os.path.lexists(history): raise RuntimeError('A migration history path already exists.')
        pending_path.rename(history)
    # A schema upgrade already made a fresh retained backup immediately before
    # migration. Do not silently upload a second, different snapshot here.
    if not migrated: backup(release=destination)
    run('systemctl', 'enable', '--now', 'planner-backup.timer', 'planner-certificates.timer')
    print('Installed ' + manifest['release'] + '. Complete the Tailscale Serve and phone checks in the guide.')


def check():
    health(); database('check'); database('runtime-check')
    run('systemctl', 'is-active', 'planner-web', 'planner-api', 'mssql-server', 'tailscaled')
    run('systemctl', 'list-timers', 'planner-*', '--no-pager')
    record = json.loads((STATE / 'last-backup.json').read_text())
    age = dt.datetime.now(dt.timezone.utc) - dt.datetime.fromisoformat(record['utc'])
    if age > dt.timedelta(hours=30): raise RuntimeError('The last verified off-server backup is more than 30 hours old.')
    print('Applications and database respond; a recent off-server backup is recorded. Also test sign-in and saving from your phone.')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest='action', required=True)
    commands.add_parser('bootstrap')
    configure_parser = commands.add_parser('configure')
    configure_parser.add_argument('--hostname', required=True)
    configure_parser.add_argument('--recipient-file', type=Path, required=True)
    configure_parser.add_argument('--backup-remote', required=True)
    deploy_parser = commands.add_parser('deploy')
    deploy_parser.add_argument('release', type=Path)
    deploy_parser.add_argument('--database-backup', type=Path)
    deploy_parser.add_argument('--inventory', type=Path)
    deploy_parser.add_argument('--migration', type=Path)
    deploy_parser.add_argument('--resume-import', action='store_true', help='Explicitly reuse a restored initial database after an interrupted first install; row counts must still match.')
    deploy_parser.add_argument('--resume-migrated', action='store_true', help='Resume the same release after its migration succeeded; never rerun that migration.')
    commands.add_parser('backup')
    commands.add_parser('check')
    commands.add_parser('renew-certificates')
    account_parser = commands.add_parser('account')
    account_parser.add_argument('account_action', choices=['create', 'reset-password', 'disable', 'enable'])
    account_parser.add_argument('username')
    args = parser.parse_args()
    if platform.system() != 'Linux' or os.geteuid() != 0: raise RuntimeError('Run with sudo on the Linux server.')
    # Serialize deployments, certificate restarts and backups. No overlapping jobs.
    import fcntl
    lock_fd = os.open('/run/lock/planner-deployment.lock', os.O_WRONLY | os.O_CREAT | os.O_NOFOLLOW, 0o600)
    with os.fdopen(lock_fd, 'w') as lock:
        lock_info = os.fstat(lock.fileno())
        if not stat.S_ISREG(lock_info.st_mode) or lock_info.st_uid != 0 or lock_info.st_mode & 0o022:
            raise RuntimeError('The Planner deployment lock is unsafe.')
        fcntl.flock(lock, fcntl.LOCK_EX)
        os.umask(0o077)
        if args.action == 'bootstrap': bootstrap()
        elif args.action == 'configure': configure(args.hostname, args.recipient_file, args.backup_remote)
        elif args.action == 'deploy': deploy(args.release.resolve(), args.database_backup, args.inventory, args.migration, args.resume_import, args.resume_migrated)
        elif args.action == 'backup': backup()
        elif args.action == 'check': check()
        elif args.action == 'renew-certificates': certificates(renew=True)
        elif args.action == 'account':
            env = dict(os.environ, PLANNER_ADMIN_CONNECTION=sql_connection('sa', read_config()['saPassword']))
            run('/usr/bin/dotnet', INSTALL / 'current/accounts/Planner.Accounts.dll', args.account_action, args.username, env=env)


if __name__ == '__main__':
    try: main()
    except (RuntimeError, OSError, ValueError, KeyError) as error:
        print(f'Planner: {error}', file=sys.stderr)
        sys.exit(1)
