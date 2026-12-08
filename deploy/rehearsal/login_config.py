"""Build isolated login-rehearsal configuration. This module performs no I/O."""
import re
from copy import deepcopy
from pathlib import PurePosixPath


def build_login_settings(database, web_password, api_password):
    """Return settings for the fixed loopback-only test hosts and a separate key ring.

    The caller must independently verify database isolation, service identities, file permissions,
    package integrity and port availability before writing these secret-bearing settings or
    starting a process. The function itself neither writes files nor changes services.
    """
    match = re.fullmatch(r'Planner_Rehearsal_(20[0-9]{6}_[0-9]{6})_AppTest', database)
    if not match:
        raise ValueError('Use a separately named application rehearsal database.')
    for password in (web_password, api_password):
        if (not isinstance(password, str) or not 24 <= len(password) <= 128
                or any(ord(char) < 32 or ord(char) == 127 for char in password)):
            raise ValueError('The protected runtime configuration is invalid.')

    stamp = match.group(1)
    key_ring = str(PurePosixPath('/opt/planner-login-rehearsals') / stamp / 'keys')

    def connection(user, password):
        quoted = '"' + password.replace('"', '""') + '"'
        return (f'Server=tcp:localhost,1433;Database={database};User ID={user};Password={quoted};'
                'Encrypt=True;TrustServerCertificate=False;Connect Timeout=20')

    identity = {
        'KeyRingPath': key_ring,
        'CertificatePath': '/etc/planner/login-keys/protection.crt',
        'CertificateKeyPath': '/etc/planner/login-keys/protection.key',
    }
    logging = {'LogLevel': {'Default': 'Warning', 'Microsoft.AspNetCore': 'Warning',
                            'System.Net.Http.HttpClient': 'Warning',
                            'Microsoft.EntityFrameworkCore.Database.Command': 'Warning'}}
    common = {'AllowedHosts': 'localhost;127.0.0.1', 'PlannerIdentity': identity,
              'PlannerDemo': {'Enabled': False, 'EntryUrl': 'https://demo.kylesplanner.co.uk/Demo'},
              'Logging': logging}
    web_connection = connection('PlannerWeb', web_password)
    api_connection = connection('PlannerApi', api_password)
    web = dict(deepcopy(common),
               ConnectionStrings={'PlannerDb': web_connection, 'PlannerIdentity': web_connection},
               PlannerHosting={'BehindReverseProxy': True},
               PlannerApi={'BaseUrl': 'https://127.0.0.1:59291/'},
               Kestrel={'Endpoints': {'Http': {'Url': 'http://127.0.0.1:59293'}}},
               HttpsRedirection={'HttpsPort': 443})
    api = dict(deepcopy(common),
               ConnectionStrings={'PlannerDb': api_connection, 'PlannerIdentity': api_connection},
               Kestrel={'Endpoints': {'Https': {'Url': 'https://127.0.0.1:59291',
                        'Certificate': {'Path': '/etc/planner/api-tls/server.crt',
                                        'KeyPath': '/etc/planner/api-tls/server.key'}}}})
    return web, api


def loopback_proxy_config():
    """Return a fixed, isolated Caddy configuration; the caller must validate it before use."""
    return '''{
    admin off
    auto_https off
}
http://localhost:59292, http://127.0.0.1:59292 {
    bind 127.0.0.1
    reverse_proxy 127.0.0.1:59293 {
        header_up Host localhost
        header_up X-Forwarded-Proto https
    }
}
'''
