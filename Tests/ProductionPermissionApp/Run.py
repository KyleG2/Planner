#!/usr/bin/env python3
"""Run real web/API hosts with least-privilege logins against fictional LocalDB data only."""
import base64
import hashlib
import http.cookiejar
import json
import os
import re
import socket
import struct
import subprocess
import sys
import time
import urllib.parse
import urllib.request
import uuid
from html.parser import HTMLParser
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SERVER = r'(localdb)\PlannerRehearsalFixture_20261208'
DB = 'Planner_Rehearsal_20261208_190000_AppTest'
WEB = 'PlannerFictionalWeb_20261208_190000'
API = 'PlannerFictionalApi_20261208_190000'
WEB_PASSWORD = 'Fictional-Web-Only-20261208-Password!'
API_PASSWORD = 'Fictional-Api-Only-20261208-Password!'
ACCOUNT_PASSWORD = 'Fictional-Account-Only-20261208!'
WORK = ROOT / 'tmp' / ('production-permission-app-run-' + uuid.uuid4().hex)


def sql(query, *, database='master', user=None, password=None):
    command = ['sqlcmd', '-S', SERVER, '-b', '-h', '-1', '-W', '-d', database]
    command += ['-E'] if user is None else ['-U', user, '-P', password]
    session = ('SET QUOTED_IDENTIFIER ON; SET ANSI_NULLS ON; SET ANSI_PADDING ON; SET ANSI_WARNINGS ON; '
               'SET ARITHABORT ON; SET CONCAT_NULL_YIELDS_NULL ON; SET NUMERIC_ROUNDABORT OFF; ')
    result = subprocess.run(command + ['-Q', session + query], capture_output=True, text=True, timeout=45)
    if result.returncode:
        # SQL output is fictional fixture-only, but avoid printing its contents.
        match = re.search(r'(?:Msg|Error:)\s*(\d+)', result.stdout + result.stderr)
        raise RuntimeError('A fictional SQL fixture operation failed' + (f' (SQL {match.group(1)})' if match else '') + '.')
    return result.stdout.strip()


def identity_hash(password):
    salt = bytes(range(16))  # Fictional test account only; never use this for a real account.
    iterations = 100000
    derived = hashlib.pbkdf2_hmac('sha512', password.encode(), salt, iterations, dklen=32)
    return base64.b64encode(b'\x01' + struct.pack('>III', 2, iterations, len(salt)) + salt + derived).decode()


class TokenParser(HTMLParser):
    def __init__(self):
        super().__init__(); self.token = None
    def handle_starttag(self, tag, attrs):
        attrs = dict(attrs)
        if tag == 'input' and attrs.get('name') == '__RequestVerificationToken':
            self.token = attrs.get('value')


def main():
    if os.name != 'nt' or WORK.exists():
        raise RuntimeError('The fictional Windows fixture is unavailable or already used.')
    for port in (59311, 59313):
        with socket.socket() as test:
            test.bind(('127.0.0.1', port))
    check = sql(f"SET NOCOUNT ON; SELECT user_access_desc FROM sys.databases WHERE name=N'{DB}';")
    if check != 'RESTRICTED_USER':
        raise RuntimeError('The fictional database is not restricted.')
    WORK.mkdir(mode=0o700)
    keyring = WORK / 'keys'; keyring.mkdir()
    base_env = {name: value for name, value in os.environ.items() if name.upper() in {
        'PATH', 'SYSTEMROOT', 'WINDIR', 'TEMP', 'TMP', 'USERPROFILE', 'LOCALAPPDATA', 'APPDATA', 'PROGRAMDATA'}}
    base_env.update(ASPNETCORE_ENVIRONMENT='Development', DOTNET_ENVIRONMENT='Development',
                    DOTNET_NOLOGO='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
    def connection(user, password):
        return f'Server={SERVER};Database={DB};User ID={user};Password={password};Encrypt=True;TrustServerCertificate=True;Connect Timeout=10'
    common = {'AllowedHosts': 'localhost;127.0.0.1', 'PlannerDemo': {'Enabled': False},
              'PlannerIdentity': {'KeyRingPath': str(keyring)},
              'Logging': {'LogLevel': {'Default': 'Warning'}}}
    web = dict(common, ConnectionStrings={'PlannerDb': connection(WEB, WEB_PASSWORD), 'PlannerIdentity': connection(WEB, WEB_PASSWORD)},
               PlannerApi={'BaseUrl': 'http://127.0.0.1:59311/'}, Kestrel={'Endpoints': {'Http': {'Url': 'http://127.0.0.1:59313'}}})
    api = dict(common, ConnectionStrings={'PlannerDb': connection(API, API_PASSWORD), 'PlannerIdentity': connection(API, API_PASSWORD)},
               Kestrel={'Endpoints': {'Http': {'Url': 'http://127.0.0.1:59311'}}})
    for part, settings in (('web', web), ('api', api)):
        with (WORK / (part + '.json')).open('x', encoding='utf-8') as stream:
            json.dump(settings, stream)
    hashed = identity_hash(ACCOUNT_PASSWORD)
    children = []; logs = []
    try:
        sql(f"ALTER DATABASE [{DB}] SET MULTI_USER;")
        sql(f"ALTER LOGIN [{WEB}] ENABLE; ALTER LOGIN [{API}] ENABLE;")
        for user, password, dbuser, api_user in ((WEB, WEB_PASSWORD, 'PlannerWeb', False), (API, API_PASSWORD, 'PlannerApi', True)):
            query = f"""SET NOCOUNT ON;
IF USER_NAME()<>N'{dbuser}' OR IS_ROLEMEMBER(N'db_owner')<>0 OR IS_SRVROLEMEMBER(N'sysadmin')<>0
    THROW 51000,'Unexpected fictional SQL identity or elevated role.',1;
IF IS_ROLEMEMBER(N'PlannerApplication')<>{1 if api_user else 0}
    THROW 51000,'Unexpected fictional planner role.',1;
IF COALESCE(HAS_PERMS_BY_NAME(N'Planning.Routines',N'OBJECT',N'SELECT'),0)<>{1 if api_user else 0}
    THROW 51000,'Unexpected fictional planning permission.',1;
SELECT 1;"""
            if sql(query, database=DB, user=user, password=password) != '1':
                raise RuntimeError('The fictional SQL login did not pass its role checks.')
        update = f"""SET NOCOUNT ON;
IF DB_NAME()<>N'{DB}' OR (SELECT COUNT(*) FROM [Identity].[AspNetUsers])<>2 OR EXISTS
  (SELECT 1 FROM [Identity].[AspNetUsers] WHERE Id NOT IN
   ('11111111-1111-4111-8111-111111111111','22222222-2222-4222-8222-222222222222'))
    THROW 51000,'Unexpected fictional accounts.',1;
UPDATE [Identity].[AspNetUsers] SET PasswordHash=N'{hashed}', SecurityStamp=N'fictional-security-stamp',
  ConcurrencyStamp=N'fictional-concurrency-stamp', AccessFailedCount=0, LockoutEnd=NULL
WHERE Id='11111111-1111-4111-8111-111111111111' AND UserName=N'FixtureOne';
IF @@ROWCOUNT<>1 THROW 51000,'Fictional account unavailable.',1;"""
        sql(update, database=DB)
        for part, project in (('api', 'Planner.Api'), ('web', 'Planner App')):
            env = dict(base_env, PLANNER_CONFIG_FILE=str(WORK / (part + '.json')))
            dll = ROOT / project / 'bin/Release/net10.0' / ('Planner.Api.dll' if part == 'api' else 'Planner App.dll')
            if not dll.is_file(): raise RuntimeError('A fictional test host has not been built.')
            log = (WORK / (part + '.log')).open('xb'); logs.append(log)
            children.append(subprocess.Popen(['dotnet', str(dll)], cwd=str(ROOT / project), env=env,
                                             stdout=log, stderr=subprocess.STDOUT,
                                             creationflags=subprocess.CREATE_NO_WINDOW))
        jar = http.cookiejar.CookieJar()
        browser = urllib.request.build_opener(urllib.request.ProxyHandler({}), urllib.request.HTTPCookieProcessor(jar))
        deadline = time.monotonic() + 45
        while True:
            if any(child.poll() is not None for child in children):
                raise RuntimeError('A fictional application host stopped during startup.')
            try:
                with browser.open('http://127.0.0.1:59313/Account/Login', timeout=3) as response:
                    html = response.read().decode('utf-8'); break
            except OSError:
                if time.monotonic() >= deadline: raise RuntimeError('The fictional login page did not start.')
                time.sleep(1)
        parser = TokenParser(); parser.feed(html)
        if not parser.token: raise RuntimeError('The fictional login form lacked an antiforgery token.')
        form = urllib.parse.urlencode({'Username': 'FixtureOne', 'Password': ACCOUNT_PASSWORD,
            'ReturnUrl': '/Routines/Search', '__RequestVerificationToken': parser.token}).encode()
        request = urllib.request.Request('http://127.0.0.1:59313/Account/Login', data=form)
        with browser.open(request, timeout=30) as response:
            page = response.read().decode('utf-8')
            if response.status != 200 or '/Routines/Search' not in response.url:
                raise RuntimeError('The fictional account did not sign in successfully.')
        if 'Synthetic routine one' not in page or 'Synthetic routine two' in page or 'could not be loaded' in page:
            raise RuntimeError('The fictional routine page or owner isolation did not pass.')
        with browser.open('http://127.0.0.1:59313/Schedule/Data?year=2026&month=12', timeout=30) as response:
            if response.status != 200: raise RuntimeError('The fictional calendar request failed.')
            json.load(response)
        with browser.open('http://127.0.0.1:59313/Drafts/Edit?kind=R&type=Regular', timeout=30) as response:
            draft_page = response.read().decode('utf-8')
        draft_parser = TokenParser(); draft_parser.feed(draft_page)
        if not draft_parser.token: raise RuntimeError('The fictional draft form lacked an antiforgery token.')
        draft_id = str(uuid.uuid4())
        draft_body = json.dumps({'id': draft_id, 'kind': 'R', 'sourceId': None,
                                 'type': 'Regular', 'title': 'Fictional draft'}).encode()
        draft_request = urllib.request.Request('http://127.0.0.1:59313/Drafts/Begin', data=draft_body,
            headers={'Content-Type': 'application/json', 'RequestVerificationToken': draft_parser.token})
        with browser.open(draft_request, timeout=30) as response:
            draft = json.load(response)
            if response.status != 200 or str(draft.get('id', '')).lower() != draft_id:
                raise RuntimeError('The fictional draft was not created.')
        with browser.open('http://127.0.0.1:59313/Drafts/Data/' + draft_id, timeout=30) as response:
            if str(json.load(response).get('id', '')).lower() != draft_id:
                raise RuntimeError('The fictional draft was not readable after creation.')
        print('Real web and API hosts signed in a fictional account with non-admin, production-equivalent SQL roles.')
        print('Fictional routines and calendar loaded, another owner was isolated, and a private draft was created and read.')
    finally:
        for child in children:
            if child.poll() is None: child.terminate()
        for child in children:
            try: child.wait(timeout=15)
            except subprocess.TimeoutExpired: child.kill(); child.wait(timeout=10)
        for log in logs: log.close()
        sql(f"ALTER LOGIN [{WEB}] DISABLE; ALTER LOGIN [{API}] DISABLE; ALTER DATABASE [{DB}] SET RESTRICTED_USER WITH ROLLBACK IMMEDIATE;")
        print('Fictional hosts stopped; fictional SQL logins disabled and fixture restricted.')


if __name__ == '__main__':
    try:
        main()
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(str(error), file=sys.stderr); sys.exit(1)
