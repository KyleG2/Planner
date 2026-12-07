"""Read-only deployment contract checks; never creates users, SQL databases or certificates."""
import importlib.util
import os
import stat
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import Mock, patch
import json

SOURCE = Path(__file__).resolve().parents[1] / 'deploy/demo/demo_server.py'
spec = importlib.util.spec_from_file_location('demo_server', SOURCE)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class DeploymentBoundary(unittest.TestCase):
    @unittest.skipUnless(os.name == 'posix', 'POSIX directory modes require Linux/Unix.')
    def test_service_directories_keep_their_modes_under_a_private_file_umask(self):
        with tempfile.TemporaryDirectory() as directory:
            previous = os.umask(0o077)
            try:
                for name, mode in [('config', 0o755), ('state', 0o755), ('api-tls', 0o750), ('login-keys', 0o750)]:
                    path = Path(directory) / name
                    module.create_directory(path, mode)
                    self.assertEqual(stat.S_IMODE(path.stat().st_mode), mode)
                private_file = Path(directory) / 'credential'
                private_file.write_text('example')
                self.assertEqual(stat.S_IMODE(private_file.stat().st_mode), 0o600)
            finally:
                os.umask(previous)

    def test_directory_creation_does_not_adopt_or_chmod_an_existing_path(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory)
            with patch.object(module.os, 'chmod') as chmod:
                with self.assertRaises(FileExistsError):
                    module.create_directory(target, 0o755)
                chmod.assert_not_called()

    def test_runtime_guard_rejects_an_old_or_missing_shared_framework(self):
        for output in ['Microsoft.NETCore.App 10.0.13 [path]\nMicrosoft.AspNetCore.App 10.0.12 [path]',
                       'Microsoft.NETCore.App 10.0.13 [path]',
                       'Microsoft.NETCore.App 10.0.13-preview.1 [path]\nMicrosoft.AspNetCore.App 10.0.13-preview.1 [path]']:
            with patch.object(module.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout=output)):
                with self.assertRaisesRegex(ValueError, 'patched'):
                    module.require_patched_runtime()

    def test_runtime_guard_accepts_patched_frameworks_alongside_old_versions(self):
        output = 'Microsoft.NETCore.App 10.0.12 [path]\nMicrosoft.NETCore.App 10.0.14 [path]\nMicrosoft.AspNetCore.App 10.0.14 [path]\n'
        with patch.object(module.subprocess, 'run', return_value=SimpleNamespace(returncode=0, stdout=output)):
            module.require_patched_runtime()

    def test_database_boundary(self):
        for name in ['Planner_Demo', 'Acceptance_123_DemoTest']:
            self.assertEqual(module.database_name(name), name)
        for name in ['PlannerDb', 'master', 'Planner_Demo;DROP DATABASE x', '../Planner_Demo', 'X' * 65 + '_Demo']:
            with self.assertRaises(ValueError):
                module.database_name(name)

    def test_sql_password_quoting_and_tls(self):
        text = module.sql_connection('PlannerDemoWeb', 'spaces;"quotes', 'Planner_Demo')
        self.assertIn('Password="spaces;""quotes";', text)
        self.assertIn('Encrypt=True;TrustServerCertificate=False;', text)
        self.assertNotIn('PlannerDb', text)

    def test_test_database_switch_never_rewrites_password_text(self):
        connection = module.sql_connection('sa', 'example;Database=Planner_Demo;"quotes', 'Planner_Demo')
        switched = module.connection_for_database(connection, 'Planner_Demo', 'Acceptance_123_DemoTest')
        self.assertTrue(switched.startswith('Server=tcp:localhost,1433;Database=Acceptance_123_DemoTest;'))
        self.assertEqual(switched.split(';User ID=', 1)[1], connection.split(';User ID=', 1)[1])
        with self.assertRaises(ValueError):
            module.connection_for_database(connection, 'Other_Demo', 'Acceptance_123_DemoTest')

    def test_existing_admin_requires_a_regular_root_only_file(self):
        file = Mock()
        file.is_symlink.return_value = False
        file.is_file.return_value = True
        file.stat.return_value = SimpleNamespace(st_uid=0, st_mode=0o100600)
        file.read_text.return_value = json.dumps({'saPassword': 'example credential'})
        with patch.object(module, 'EXISTING_ADMIN', file):
            self.assertEqual(module.existing_sql_admin(), ('sa', 'example credential'))
            for uid, mode in [(1000, 0o100600), (0, 0o100640), (0, 0o100604)]:
                file.stat.return_value = SimpleNamespace(st_uid=uid, st_mode=mode)
                with self.assertRaises(ValueError):
                    module.existing_sql_admin()
            file.is_symlink.return_value = True
            with self.assertRaises(ValueError):
                module.existing_sql_admin()

    def test_server_acceptance_targets_a_new_database_without_fixed_login_provisioning(self):
        with tempfile.TemporaryDirectory() as directory:
            # Match database_command's resolved release path, including Windows short-name aliases.
            base = Path(directory).resolve()
            release = base / 'releases/planner-demo-test'
            (release / 'acceptance').mkdir(parents=True)
            (release / 'acceptance/DemoSessionsSql.dll').touch()
            package = base / 'sqlpackage'; package.touch()
            state = {'database': 'Planner_Demo', 'adminConnection': module.sql_connection('sa', 'example password', 'Planner_Demo'),
                     'webPassword': 'example web', 'apiPassword': 'example api'}
            (base / 'admin.private.json').write_text(json.dumps(state))
            with patch.object(module, 'CONFIG', base), patch.object(module, 'APP', base), patch.object(module, 'root_only'), \
                 patch.object(module, 'require_patched_runtime'), patch.object(module, 'publish_schema') as publish, \
                 patch.object(module, 'command') as command, patch('builtins.print'):
                module.database_command('sql-test', release, package)
                self.assertEqual([call.args[2] for call in command.call_args_list[:-1]], ['create', 'init-identity', 'check'])
                acceptance = command.call_args_list[-1]
                self.assertEqual(acceptance.args[1], release / 'acceptance/DemoSessionsSql.dll')
                env = acceptance.kwargs['env']
                self.assertNotEqual(env['PLANNER_DATABASE'], 'Planner_Demo')
                self.assertTrue(env['PLANNER_DATABASE'].endswith('_DemoTest'))
                module.database_name(env['PLANNER_DATABASE'])
                self.assertEqual(env['PLANNER_DEMO_TEST_CONNECTION'], env['PLANNER_ADMIN_CONNECTION'])
                self.assertEqual(publish.call_args.args[2], env['PLANNER_ADMIN_CONNECTION'])
                self.assertEqual(json.loads((base / 'admin.private.json').read_text()), state)

    def test_publish_profile_is_removed_even_when_sqlpackage_fails(self):
        with tempfile.TemporaryDirectory() as directory:
            base = Path(directory)
            def fail(*args, **kwargs):
                profile_path = Path(next(arg[len('/Profile:'):] for arg in args if str(arg).startswith('/Profile:')))
                self.assertTrue(profile_path.is_file())
                root = module.ET.fromstring(profile_path.read_bytes())
                self.assertEqual(root.find('.//{*}TargetConnectionString').text, 'example connection')
                raise RuntimeError('synthetic publish failure')
            with patch.object(module, 'CONFIG', base), patch.object(module, 'command', side_effect=fail):
                with self.assertRaises(RuntimeError):
                    module.publish_schema(base, 'sqlpackage', 'example connection')
            self.assertEqual(list(base.glob('*.publish.xml')), [])

    def test_prepare_refuses_existing_paths_before_any_system_change(self):
        with tempfile.TemporaryDirectory() as directory:
            target = Path(directory)
            with patch.object(module, 'CONFIG', target), patch.object(module, 'root_only'), patch.object(module, 'command') as command:
                with self.assertRaisesRegex(ValueError, 'already exist'):
                    module.configure('kylesplanner.co.uk', 'Planner_Demo', '')
                command.assert_not_called()

    def test_unsafe_domains_and_sources_never_reach_system_changes(self):
        with patch.object(module, 'root_only'), patch.object(module, 'command') as command:
            for domain, source in [('https://kylesplanner.co.uk', ''), ('good.co.uk;bad', ''),
                                   ('kylesplanner.co.uk', 'http://github.com/person/repo'),
                                   ('kylesplanner.co.uk', 'https://github.com.evil.example/repo'),
                                   ('kylesplanner.co.uk', 'https://person:secret@github.com/person/repo')]:
                with self.assertRaises(ValueError):
                    module.configure(domain, 'Planner_Demo', source)
            command.assert_not_called()

    def test_database_operations_require_a_demo_release_directory(self):
        with patch.object(module, 'root_only'), patch.object(module, 'command') as command:
            for path in ['/opt/planner/current', '/opt/planner-demo/releases/../../planner/current', '/tmp/planner-demo-test']:
                with self.assertRaises(ValueError):
                    module.database_command('database', path, '/missing/sqlpackage')
            command.assert_not_called()


if __name__ == '__main__':
    unittest.main(verbosity=2)
