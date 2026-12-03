#!/usr/bin/env python3
"""Stage a shared public login and a separate demo host; never changes live configuration.

Run after reviewing the persistent app upgrade. The output contains protected copies of the
current configuration with URL/host changes only. Database connections and login keys stay
separate. Installing the staged files and changing Caddy are explicit deployment steps.
"""
import argparse
import copy
import json
import os
import platform
import re
from pathlib import Path

NORMAL = Path('/etc/planner/web.json')
DEMO = Path('/etc/planner-demo')
PREVIEW = DEMO / 'login-preview'


def hostname(value):
    if not re.fullmatch(r'(?:[a-z0-9](?:[a-z0-9-]*[a-z0-9])?\.)+[a-z]{2,}', value):
        raise ValueError('Use a DNS hostname without a scheme, port or path.')
    return value


def database(settings):
    # Both installed helpers generate this prefix. Match it rather than searching inside a
    # quoted password, which may itself contain text that looks like connection properties.
    value = settings.get('ConnectionStrings', {}).get('PlannerDb', '')
    match = re.match(r'^Server=tcp:localhost,1433;Database=([A-Za-z][A-Za-z0-9_]*);', value)
    if not match:
        raise ValueError('Inspect the SQL connection format before preparing login integration.')
    return match[1]


def proposals(normal, web, api, domain, demo_domain):
    hostname(domain); hostname(demo_domain)
    if demo_domain in (domain, 'www.' + domain) or domain == 'www.' + demo_domain:
        raise ValueError('Normal accounts and demo visitors require separate hostnames.')
    normal_db, web_db, api_db = database(normal), database(web), database(api)
    if normal_db.lower().endswith(('_demo', '_demotest')) or not web_db.lower().endswith(('_demo', '_demotest')) or normal_db.lower() == web_db.lower() or web_db.lower() != api_db.lower():
        raise ValueError('Keep the normal database separate from the shared demo web/API database.')
    if normal.get('PlannerDemo', {}).get('Enabled') or web.get('PlannerDemo', {}).get('Enabled') is not True or api.get('PlannerDemo', {}).get('Enabled') is not True:
        raise ValueError('Normal authentication must remain enabled only on the normal account host.')
    result = copy.deepcopy({'normal-web.private.json':normal, 'demo-web.private.json':web, 'demo-api.private.json':api})
    for name, hosts in [('normal-web.private.json', [domain, 'www.' + domain]), ('demo-web.private.json', [demo_domain])]:
        settings = result[name]
        old = settings.get('AllowedHosts', '').split(';')
        if not all(host and '*' not in host for host in old):
            raise ValueError('Review explicit AllowedHosts before preparing a public host.')
        settings['AllowedHosts'] = ';'.join(dict.fromkeys(old + hosts))
    normal_settings = result['normal-web.private.json']
    normal_settings.setdefault('PlannerDemo', {}).update(Enabled=False, EntryUrl=f'https://{demo_domain}/Demo')
    normal_settings.setdefault('PlannerHosting', {})['BehindReverseProxy'] = True
    for name in ['demo-web.private.json', 'demo-api.private.json']:
        result[name]['PlannerDemo']['SignInUrl'] = f'https://{domain}/Account/Login'
    return result


def read_private(path):
    if path.is_symlink() or not path.is_file():
        raise ValueError('An expected protected configuration file is missing or linked.')
    metadata = path.stat()
    if metadata.st_uid != 0 or metadata.st_mode & 0o007:
        raise ValueError('Existing configuration must be root-owned and inaccessible to other users.')
    return json.loads(path.read_text())


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--domain', type=hostname, default='kylesplanner.co.uk')
    parser.add_argument('--demo-domain', type=hostname, default='demo.kylesplanner.co.uk')
    args = parser.parse_args()
    if platform.system() != 'Linux' or os.geteuid() != 0:
        raise ValueError('Run with sudo on the Ubuntu host.')
    if PREVIEW.exists() or PREVIEW.is_symlink():
        raise ValueError('The preview directory already exists. Review its files before preparing another copy.')
    settings = proposals(read_private(NORMAL), read_private(DEMO / 'web.private.json'),
                         read_private(DEMO / 'api.private.json'), args.domain, args.demo_domain)
    os.umask(0o077)
    PREVIEW.mkdir(mode=0o700)
    PREVIEW.chmod(0o700)
    for name, value in settings.items():
        path = PREVIEW / name
        with path.open('x', encoding='utf8') as stream:
            json.dump(value, stream, indent=2)
        path.chmod(0o600)
    print('Prepared three protected configuration proposals in ' + str(PREVIEW))
    print('Existing live configuration, services, SQL data and public routes have not been changed.')


if __name__ == '__main__':
    try:
        main()
    except (ValueError, OSError, KeyError, TypeError, json.JSONDecodeError) as error:
        print(str(error) if isinstance(error, ValueError) and not isinstance(error, json.JSONDecodeError)
              else 'Preparation failed. Inspect protected configuration without displaying credentials.')
        raise SystemExit(1)
