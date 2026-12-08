"""Check the isolated login configuration without SQL, credentials or running services."""
import importlib.util
import json
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('login_config', ROOT / 'deploy/rehearsal/login_config.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class LoginRehearsalConfiguration(unittest.TestCase):
    def setUp(self):
        self.database = 'Planner_Rehearsal_20261208_013709_AppTest'
        self.web_password = 'fictional-web-pass-123456789'
        self.api_password = 'fictional-api-pass-123456789'

    def test_hosts_use_only_the_new_copy_and_separate_keys(self):
        web, api = module.build_login_settings(self.database, self.web_password, self.api_password)
        for settings in (web, api):
            self.assertIn('Database=' + self.database + ';', settings['ConnectionStrings']['PlannerDb'])
            self.assertEqual(settings['ConnectionStrings']['PlannerIdentity'], settings['ConnectionStrings']['PlannerDb'])
            self.assertNotIn('Database=PlannerDb;', settings['ConnectionStrings']['PlannerDb'])
            self.assertIn('Encrypt=True;TrustServerCertificate=False;', settings['ConnectionStrings']['PlannerDb'])
            self.assertEqual(settings['PlannerIdentity']['KeyRingPath'], '/opt/planner-rehearsal-shared/20261208_013709/keys')
            self.assertFalse(settings['PlannerDemo']['Enabled'])
            self.assertEqual(settings['AllowedHosts'], 'localhost;127.0.0.1')
        self.assertIn('User ID=PlannerRehearsalWeb_20261208_013709;', web['ConnectionStrings']['PlannerDb'])
        self.assertIn('User ID=PlannerRehearsalApi_20261208_013709;', api['ConnectionStrings']['PlannerDb'])
        self.assertEqual(web['PlannerApi']['BaseUrl'], 'https://127.0.0.1:59291/')
        self.assertEqual(web['Kestrel']['Endpoints']['Http']['Url'], 'http://127.0.0.1:59293')
        self.assertEqual(api['Kestrel']['Endpoints']['Https']['Url'], 'https://127.0.0.1:59291')
        web['PlannerIdentity']['KeyRingPath'] = 'synthetic change'
        self.assertEqual(api['PlannerIdentity']['KeyRingPath'], '/opt/planner-rehearsal-shared/20261208_013709/keys')

    def test_refuses_live_or_existing_rehearsal_names(self):
        for database in ('PlannerDb', 'Planner_Rehearsal_20261208_013709_CopyTest',
                         'Planner_Rehearsal_20261208_013709_AppTest;Database=PlannerDb'):
            with self.subTest(database=database), self.assertRaises(ValueError):
                module.build_login_settings(database, self.web_password, self.api_password)

    def test_passwords_are_quoted_and_validation_does_not_echo_them(self):
        password = 'synthetic-";Database=PlannerDb;123456'
        web, _ = module.build_login_settings(self.database, password, self.api_password)
        self.assertIn('Password="synthetic-"";Database=PlannerDb;123456";', web['ConnectionStrings']['PlannerDb'])
        with self.assertRaises(ValueError) as error:
            module.build_login_settings(self.database, 'short-secret', self.api_password)
        self.assertNotIn('short-secret', str(error.exception))
        with self.assertRaises(ValueError):
            module.build_login_settings(self.database, 'fictional-password-with\nnewline', self.api_password)

    def test_proxy_is_loopback_only_and_has_no_admin_listener(self):
        config = module.loopback_proxy_config()
        self.assertIn('admin off', config)
        self.assertIn('bind 127.0.0.1', config)
        self.assertIn('reverse_proxy 127.0.0.1:59293', config)
        self.assertIn('header_up X-Forwarded-Proto https', config)
        self.assertNotIn('0.0.0.0', config)

    def test_process_uses_clean_environment_and_pinned_release(self):
        for kind in ('web', 'api'):
            command = module.application_command(self.database, kind)
            self.assertEqual(command[:2], ['/usr/bin/env', '-i'])
            self.assertIn('ASPNETCORE_ENVIRONMENT=Production', command)
            self.assertIn('PLANNER_CONFIG_FILE=/run/credentials/planner-rehearsal-' + kind + '-20261208_013709.service/config', command)
            self.assertIn('/opt/planner-demo/releases/planner-demo-feedback-20261207-review4/', command[-1])
            self.assertNotIn('/opt/planner/current', ' '.join(command))
        with self.assertRaises(ValueError):
            module.application_command('PlannerDb', 'web')

    def check_with_sql_client(self, kind, settings, database=None):
        dll = ROOT / 'tools/Planner.RehearsalConfigCheck/bin/Release/net10.0/Planner.RehearsalConfigCheck.dll'
        return subprocess.run(['dotnet', str(dll), kind, database or self.database],
                              input=json.dumps(settings), text=True, capture_output=True, timeout=20)

    def test_actual_sql_parser_accepts_quoted_password_and_rejects_wrong_identity(self):
        web, api = module.build_login_settings(self.database, 'synthetic-";Database=PlannerDb;123456', self.api_password)
        for kind, settings in (('web', web), ('api', api)):
            result = self.check_with_sql_client(kind, settings)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertNotIn('synthetic-', result.stdout + result.stderr)
        web['ConnectionStrings']['PlannerIdentity'] = web['ConnectionStrings']['PlannerIdentity'].replace(
            'Database=' + self.database + ';', 'Database=PlannerDb;')
        result = self.check_with_sql_client('web', web)
        self.assertNotEqual(result.returncode, 0)
        self.assertNotIn('synthetic-', result.stdout + result.stderr)

    def test_checker_rejects_extra_listener_and_live_database_argument(self):
        web, _ = module.build_login_settings(self.database, self.web_password, self.api_password)
        web['Kestrel']['Endpoints']['Extra'] = {'Url': 'http://0.0.0.0:80'}
        self.assertNotEqual(self.check_with_sql_client('web', web).returncode, 0)
        self.assertNotEqual(self.check_with_sql_client('web', web, 'PlannerDb').returncode, 0)

    def test_checker_rejects_the_personal_key_ring(self):
        web, _ = module.build_login_settings(self.database, self.web_password, self.api_password)
        web['PlannerIdentity']['KeyRingPath'] = '/opt/planner/current/keys'
        self.assertNotEqual(self.check_with_sql_client('web', web).returncode, 0)


if __name__ == '__main__':
    unittest.main(verbosity=2)
