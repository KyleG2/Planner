#!/usr/bin/env python3
"""Separate demo preparation; never invokes the private planner installer or restores backups.

Inspect is read-only. Configure creates demo users, certificates and private configuration.
Database initializes a *new* demo only. Service installation and public routing are explicit
reviewed commands in RUNBOOK.md, rather than side effects of these helpers.
"""
import argparse
import getpass
import json
import os
import platform
import re
import secrets
import shutil
import socket
import subprocess
import sys
import tempfile
from datetime import datetime, timezone
from pathlib import Path
from urllib.parse import urlparse
from xml.etree import ElementTree as ET

try:
    import grp
    import pwd
except ImportError:  # Importable for read-only contract tests on the development PC.
    grp = pwd = None

CONFIG = Path('/etc/planner-demo')
STATE = Path('/var/lib/planner-demo')
APP = Path('/opt/planner-demo')
WEB, API, KEYS = 'planner-demo-web', 'planner-demo-api', 'planner-demo-keys'
EXISTING_ADMIN = Path('/etc/planner/administrator.json')


def database_name(value):
    if not re.fullmatch(r'[A-Za-z][A-Za-z0-9_]{0,53}_Demo(?:Test)?', value):
        raise ValueError('Choose a separate database ending in _Demo or _DemoTest.')
    return value


def command(*args, env=None):
    result = subprocess.run([str(a) for a in args], env=env, check=False)
    if result.returncode:
        raise RuntimeError(f'{Path(str(args[0])).name} failed; stop and inspect the separate demo setup.')


def root_only():
    if platform.system() != 'Linux' or os.geteuid() != 0:
        raise ValueError('Run this preparation command with sudo on the Ubuntu host.')


def require_patched_runtime():
    # ASP.NET supplies some cryptography assemblies from its shared framework, even when a
    # patched NuGet dependency is resolved. Refuse the known affected 10.0.0-10.0.12 runtimes.
    runtime = '/usr/bin/dotnet' if platform.system() == 'Linux' else 'dotnet'
    result = subprocess.run([runtime, '--list-runtimes'], capture_output=True, text=True, check=False)
    versions = {'Microsoft.NETCore.App': [], 'Microsoft.AspNetCore.App': []}
    for name, patch in re.findall(r'^(Microsoft\.(?:NETCore|AspNetCore)\.App) 10\.0\.(\d+)\s', result.stdout, re.MULTILINE):
        versions[name].append(int(patch))
    if result.returncode or any(not patches or max(patches) < 13 for patches in versions.values()):
        raise ValueError('Install patched .NET AND ASP.NET Core 10.0.13 or newer stable 10.0.x runtimes before starting the demo. Keep both at the current security patch.')


def write_private(path, value, group='root', mode=0o640):
    # Refuse symlinks; these fixed directories are root-owned and never app-writable.
    if path.is_symlink():
        raise ValueError('A configuration target is a symlink; inspect it before continuing.')
    descriptor = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, mode)
    with os.fdopen(descriptor, 'w', encoding='utf8') as stream:
        stream.write(value)
    os.chown(path, 0, grp.getgrnam(group).gr_gid)
    os.chmod(path, mode)


def create_directory(path, mode):
    # mkdir applies the process umask. Restore the explicit directory policy afterward so
    # service users can traverse their configuration/certificate paths under umask 0077.
    # Refuse an existing path rather than changing permissions on an unrelated directory.
    path.mkdir(mode=mode)
    os.chmod(path, mode)


def sql_connection(user, password, database):
    quoted = '"' + password.replace('"', '""') + '"'
    return f'Server=tcp:localhost,1433;Database={database};User ID={user};Password={quoted};Encrypt=True;TrustServerCertificate=False;Connect Timeout=20'


def existing_sql_admin():
    # Explicit opt-in: reuse only the local SQL administrator, never private runtime accounts.
    # Refuse a linked or broadly readable credential file; never print its contents.
    if EXISTING_ADMIN.is_symlink() or not EXISTING_ADMIN.is_file():
        raise ValueError('Existing private SQL administrator configuration was not found.')
    metadata = EXISTING_ADMIN.stat()
    if metadata.st_uid != 0 or metadata.st_mode & 0o077:
        raise ValueError('Existing SQL administrator configuration must be root-owned and root-only.')
    password = json.loads(EXISTING_ADMIN.read_text()).get('saPassword')
    if not isinstance(password, str) or not password:
        raise ValueError('Existing SQL administrator configuration has no usable credential.')
    return 'sa', password


def connection_for_database(connection, original, target):
    database_name(original); database_name(target)
    # Our generated prefix is fixed. Never replace arbitrary Database= text inside a password.
    prefix = f'Server=tcp:localhost,1433;Database={original};'
    if not connection.startswith(prefix):
        raise ValueError('The stored demo administrator connection has an unexpected format.')
    return f'Server=tcp:localhost,1433;Database={target};' + connection[len(prefix):]


def inspect_host():
    print('Read-only demo host preflight. No configuration, services or firewall rules are changed.')
    print(Path('/etc/os-release').read_text() if Path('/etc/os-release').exists() else platform.platform())
    for tool, args in [('uname', ['-m']), ('free', ['-h']), ('df', ['-h', '/']),
                       ('dpkg-query', ['-W', 'mssql-server']), ('ip', ['-brief', 'address']),
                       ('dotnet', ['--list-runtimes']), ('systemctl', ['is-active', 'mssql-server', 'tailscaled', 'caddy', 'planner-web', 'planner-api']),
                       ('ss', ['-ltn'])]:
        if shutil.which(tool):
            print('\n' + tool + ' ' + ' '.join(args), flush=True)
            subprocess.run([tool, *args], check=False)
    for port in (5081, 7188):
        with socket.socket() as probe:
            probe.settimeout(1)
            print(f'Demo loopback port {port}: ' + ('IN USE' if probe.connect_ex(('127.0.0.1', port)) == 0 else 'not accepting TCP'))
    print('SQL product version and certificate trust are checked by the demo admin tool before any database creation.')


def configure(domain, database, source_url, use_existing_sql_admin=False):
    root_only(); database_name(database)
    if not re.fullmatch(r'(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}', domain):
        raise ValueError('Use the chosen public domain, without scheme or path.')
    parsed = urlparse(source_url)
    if source_url and (parsed.scheme != 'https' or parsed.hostname != 'github.com' or parsed.username or parsed.password):
        raise ValueError('Source URL must be an HTTPS github.com repository address.')
    # Complete the collision preflight before creating users or directories.
    for target in (CONFIG, STATE, Path('/usr/local/share/ca-certificates/planner-demo-local.crt')):
        if target.exists() or target.is_symlink():
            raise ValueError('Demo paths already exist. Inspect partial preparation; configure does not overwrite it.')
    for name in (WEB, API):
        try:
            pwd.getpwnam(name)
        except KeyError:
            continue
        raise ValueError('A demo operating-system user already exists; inspect before continuing.')
    for name in (WEB, API, KEYS):
        try:
            grp.getgrnam(name)
        except KeyError:
            continue
        raise ValueError('A demo group already exists; inspect before continuing.')
    for tool in ('openssl', 'groupadd', 'useradd', 'usermod', 'update-ca-certificates', 'dotnet'):
        if not shutil.which(tool):
            raise ValueError('Install required host tool first: ' + tool)
    require_patched_runtime()
    for port in (5081, 7188):
        with socket.socket() as probe:
            if probe.connect_ex(('127.0.0.1', port)) == 0:
                raise ValueError(f'Demo port {port} is already in use. Resolve this before preparation.')
    if use_existing_sql_admin:
        username, password = existing_sql_admin()
    else:
        username = input('SQL administrator login [sa]: ').strip() or 'sa'
        if not re.fullmatch(r'[A-Za-z][A-Za-z0-9_]{0,63}', username):
            raise ValueError('Use the local SQL administrator login name.')
        password = getpass.getpass('SQL administrator password (not echoed): ')
        if not password:
            raise ValueError('An administrator password is required.')
    os.umask(0o077)
    command('groupadd', '--system', KEYS)
    for user in (WEB, API):
        command('useradd', '--system', '--user-group', '--home-dir', '/nonexistent', '--shell', '/usr/sbin/nologin', user)
        command('usermod', '-a', '-G', KEYS, user)
    create_directory(CONFIG, 0o755); create_directory(STATE, 0o755)
    for name, group in [('local-ca', 'root'), ('api-tls', API), ('login-keys', KEYS)]:
        directory = CONFIG / name; create_directory(directory, 0o750)
        os.chown(directory, 0, grp.getgrnam(group).gr_gid)
    (STATE / 'keys').mkdir(mode=0o2770)
    os.chown(STATE / 'keys', 0, grp.getgrnam(KEYS).gr_gid); os.chmod(STATE / 'keys', 0o2770)
    ca = CONFIG / 'local-ca'
    command('openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-days', '3650',
            '-subj', '/CN=Planner Demo Local CA', '-addext', 'basicConstraints=critical,CA:TRUE',
            '-keyout', ca / 'root.key', '-out', ca / 'root.crt')
    protection = CONFIG / 'login-keys'
    command('openssl', 'req', '-x509', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-days', '3650',
            '-subj', '/CN=Planner Demo Key Protection', '-keyout', protection / 'protection.key', '-out', protection / 'protection.crt')
    for file in protection.iterdir():
        os.chown(file, 0, grp.getgrnam(KEYS).gr_gid); os.chmod(file, 0o640)
    renew_api()
    shutil.copyfile(ca / 'root.crt', '/usr/local/share/ca-certificates/planner-demo-local.crt')
    os.chmod('/usr/local/share/ca-certificates/planner-demo-local.crt', 0o644)
    command('update-ca-certificates')
    state = {'database': database, 'domain': domain, 'sourceUrl': source_url,
             'adminConnection': sql_connection(username, password, database),
             'webPassword': secrets.token_urlsafe(36), 'apiPassword': secrets.token_urlsafe(36)}
    write_private(CONFIG / 'admin.private.json', json.dumps(state, indent=2), mode=0o600)
    identity = {'KeyRingPath': str(STATE / 'keys'), 'CertificatePath': str(protection / 'protection.crt'), 'CertificateKeyPath': str(protection / 'protection.key')}
    demo = {'Enabled': True, 'IdleMinutes': 30, 'LifetimeMinutes': 120, 'MaximumSessions': 20, 'TimeZoneId': 'Europe/London', 'SourceUrl': source_url or None}
    for part, user, login in [('web', WEB, 'PlannerDemoWeb'), ('api', API, 'PlannerDemoApi')]:
        settings = {'AllowedHosts': domain + ';www.' + domain + ';localhost;127.0.0.1' if part == 'web' else 'localhost;127.0.0.1',
                    'ConnectionStrings': {'PlannerDb': sql_connection(login, state[part + 'Password'], database)},
                    'PlannerDemo': demo, 'PlannerIdentity': identity,
                    'PlanningPersistence': {'UseEfCore': False}}
        if part == 'web':
            settings.update({'PlannerApi': {'BaseUrl': 'https://localhost:7188'},
                             'PlannerHosting': {'BehindReverseProxy': True, 'BehindTailscale': False},
                             'Kestrel': {'Endpoints': {'Http': {'Url': 'http://127.0.0.1:5081'}}}})
        else:
            settings['Kestrel'] = {'Endpoints': {'Https': {'Url': 'https://127.0.0.1:7188', 'Certificate': {'Path': str(CONFIG / 'api-tls/server.crt'), 'KeyPath': str(CONFIG / 'api-tls/server.key')}}}}
        write_private(CONFIG / (part + '.private.json'), json.dumps(settings, indent=2), group=user)
    print('Separate demo configuration and certificates prepared. No database or public route was created.')


def renew_api():
    root_only()
    ca, tls = CONFIG / 'local-ca', CONFIG / 'api-tls'
    with tempfile.TemporaryDirectory(dir=ca) as scratch:
        temporary = Path(scratch)
        command('openssl', 'req', '-new', '-newkey', 'rsa:3072', '-nodes', '-sha256', '-subj', '/CN=localhost',
                '-keyout', temporary / 'server.key', '-out', temporary / 'server.csr')
        (temporary / 'extensions').write_text('subjectAltName=DNS:localhost,IP:127.0.0.1\nextendedKeyUsage=serverAuth\nkeyUsage=critical,digitalSignature,keyEncipherment\nbasicConstraints=critical,CA:FALSE\n')
        command('openssl', 'x509', '-req', '-in', temporary / 'server.csr', '-CA', ca / 'root.crt', '-CAkey', ca / 'root.key',
                '-CAcreateserial', '-days', '397', '-sha256', '-extfile', temporary / 'extensions', '-out', temporary / 'server.crt')
        for name in ('server.key', 'server.crt'):
            shutil.copyfile(temporary / name, tls / name)
            os.chown(tls / name, 0, grp.getgrnam(API).gr_gid); os.chmod(tls / name, 0o640)


def publish_schema(release, sqlpackage, connection):
    # A protected profile keeps the password out of argv, shell history and service logs.
    ns = 'http://schemas.microsoft.com/developer/msbuild/2003'
    ET.register_namespace('', ns)
    profile = ET.Element('{' + ns + '}Project', ToolsVersion='4.0')
    properties = ET.SubElement(profile, '{' + ns + '}PropertyGroup')
    ET.SubElement(properties, '{' + ns + '}TargetConnectionString').text = connection
    descriptor, name = tempfile.mkstemp(prefix='schema-', suffix='.publish.xml', dir=CONFIG)
    try:
        os.chmod(name, 0o600)
        with os.fdopen(descriptor, 'wb') as stream:
            stream.write(ET.tostring(profile, encoding='utf-8', xml_declaration=True))
        command(sqlpackage, '/Action:Publish', '/SourceFile:' + str(release / 'schema/PlannerDb.dacpac'),
                '/Profile:' + name, '/p:BlockOnPossibleDataLoss=True', '/p:DropObjectsNotInSource=False')
    finally:
        Path(name).unlink(missing_ok=True)


def database_command(action, release, sqlpackage):
    root_only()
    release = Path(release).resolve()
    if release.parent != APP / 'releases' or not re.fullmatch(r'planner-demo-[A-Za-z0-9-]{1,64}', release.name):
        raise ValueError('Select an extracted release directly inside /opt/planner-demo/releases.')
    require_patched_runtime()
    state = json.loads((CONFIG / 'admin.private.json').read_text())
    database_name(state['database'])
    if action == 'sql-test':
        if not (release / 'acceptance/DemoSessionsSql.dll').is_file():
            raise ValueError('Build a current release containing the SQL acceptance harness.')
        original = state['database']
        state['database'] = 'Planner_Acceptance_' + datetime.now(timezone.utc).strftime('%Y%m%dT%H%M%S') + '_' + secrets.token_hex(3) + '_DemoTest'
        state['adminConnection'] = connection_for_database(state['adminConnection'], original, state['database'])
    env = dict(os.environ, PLANNER_DATABASE=state['database'], PLANNER_ADMIN_CONNECTION=state['adminConnection'],
               PLANNER_DEMO_WEB_PASSWORD=state['webPassword'], PLANNER_DEMO_API_PASSWORD=state['apiPassword'])
    tool = release / 'admin/Planner.DemoAdmin.dll'
    if action in ('database', 'sql-test'):
        if not Path(sqlpackage).is_file():
            raise ValueError('Install the reviewed SqlPackage version before creating the database.')
        command('dotnet', tool, 'create', env=env)
        publish_schema(release, sqlpackage, state['adminConnection'])
        command('dotnet', tool, 'init-identity', env=env)
        if action == 'sql-test':
            command('dotnet', tool, 'check', env=env)
            env['PLANNER_DEMO_TEST_CONNECTION'] = state['adminConnection']
            command('dotnet', release / 'acceptance/DemoSessionsSql.dll', env=env)
            print('SQL acceptance passed. Synthetic test database retained: ' + state['database'])
            return
        command('dotnet', tool, 'provision', env=env)
    command('dotnet', tool, 'check', env=env)
    command('dotnet', tool, 'runtime-check', env=env)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=['inspect', 'configure', 'database', 'sql-test', 'check', 'renew-api', 'runtime-check'])
    parser.add_argument('--domain', default='kylesplanner.co.uk')
    parser.add_argument('--database', default='Planner_Demo', type=database_name)
    parser.add_argument('--source-url', default='')
    parser.add_argument('--use-existing-sql-admin', action='store_true', help='Read the root-only SQL administrator credential already stored by the private planner installer; never prints it.')
    parser.add_argument('--release')
    parser.add_argument('--sqlpackage', default='/opt/planner-demo-tools/sqlpackage')
    args = parser.parse_args()
    if args.action == 'runtime-check':
        require_patched_runtime(); print('Required patched .NET 10 shared frameworks are installed.')
    elif args.action == 'inspect':
        inspect_host()
    elif args.action == 'configure':
        configure(args.domain, args.database, args.source_url, args.use_existing_sql_admin)
    elif args.action == 'renew-api':
        renew_api(); print('Demo API certificate renewed. Restart planner-demo-api explicitly.')
    else:
        if not args.release:
            raise ValueError('Supply --release for database/sql-test/check.')
        database_command(args.action, args.release, args.sqlpackage)


if __name__ == '__main__':
    try:
        main()
    except (ValueError, RuntimeError, OSError, KeyError, json.JSONDecodeError) as error:
        # Do not print JSON, connection strings, credentials or subprocess command arguments.
        print(str(error) if isinstance(error, (ValueError, RuntimeError)) else 'Demo preparation failed. Inspect its private files and prerequisites; no credentials have been printed.', file=sys.stderr)
        sys.exit(1)
