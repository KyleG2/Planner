"""Portable release/safety checks. No services, network, sudo or database needed."""
import importlib.util
import json
import sys
import types
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

spec = importlib.util.spec_from_file_location('server', Path(__file__).resolve().parents[1] / 'planner_server.py')
server = importlib.util.module_from_spec(spec)
spec.loader.exec_module(server)


class ReleaseSafety(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory(prefix='planner-release-test-')
        self.root = Path(self.temp.name)
        files = {}
        for name in ('web/Planner App.dll', 'api/Planner.Api.dll', 'accounts/Planner.Accounts.dll',
                     'maintenance/Planner.Deployment.dll', 'ops/planner_server.py'):
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text('fixture ' + name)
            files[name] = server.file_hash(path)
        self.manifest = {'release': 'planner-test', 'schema': 'a'*64, 'target': 'ubuntu-24.04-x64',
                         'runtime': 'aspnetcore-10.0', 'files': files}
        self.save()

    def tearDown(self):
        self.temp.cleanup()

    def save(self):
        (self.root / 'release.json').write_text(json.dumps(self.manifest))

    def test_valid_release(self):
        self.assertEqual(server.verify_release(self.root), self.manifest)

    def test_changed_binary_rejected(self):
        (self.root / 'api/Planner.Api.dll').write_text('changed')
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_missing_file_rejected(self):
        (self.root / 'api/Planner.Api.dll').unlink()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_unexpected_secret_rejected(self):
        (self.root / 'passwords.json').write_text('should not be packaged')
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_path_traversal_rejected(self):
        self.manifest['files']['../../escape'] = 'a'*64
        self.save()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_absolute_path_rejected(self):
        self.manifest['files']['/etc/passwd'] = 'a'*64
        self.save()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_invalid_release_name_rejected(self):
        self.manifest['release'] = '../other'
        self.save()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_wrong_architecture_rejected(self):
        self.manifest['target'] = 'arm64'
        self.save()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_incomplete_manifest_rejected(self):
        del self.manifest['files']['api/Planner.Api.dll']
        (self.root / 'api/Planner.Api.dll').unlink()
        self.save()
        with self.assertRaises(RuntimeError): server.verify_release(self.root)

    def test_sql_password_remains_one_quoted_value(self):
        self.assertIn('Password="a"";User ID=sa";', server.sql_connection('PlannerWeb', 'a";User ID=sa'))
        self.assertIn('TrustServerCertificate=False', server.sql_connection('PlannerWeb', 'secret'))

    def test_schema_change_stops_before_services_or_backup(self):
        state_temp = tempfile.TemporaryDirectory(prefix='planner-state-test-'); self.addCleanup(state_temp.cleanup)
        state = Path(state_temp.name)
        (state / 'deployment.json').write_text(json.dumps({'release': 'planner-old', 'schema': 'b'*64}))
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run') as runner, patch.object(server, 'database') as database:
            with self.assertRaisesRegex(RuntimeError, 'Schema changed'): server.deploy(self.root)
            runner.assert_not_called(); database.assert_not_called()

    def test_private_recipient_rejected_before_writing_config(self):
        recipient = self.root / 'recipient'; recipient.write_text('AGE-SECRET-KEY-DO-NOT-UPLOAD')
        status = json.dumps({'Self': {'DNSName': 'planner.example.ts.net.'}})
        with patch.object(server, 'run', return_value=status), patch.object(server, 'save_config') as save:
            with self.assertRaisesRegex(RuntimeError, 'public recipient'):
                server.configure('planner.example.ts.net', recipient, 'personal:backup')
            save.assert_not_called()

    def deployment_state(self, pending=None):
        state_temp = tempfile.TemporaryDirectory(prefix='planner-state-test-'); self.addCleanup(state_temp.cleanup)
        state = Path(state_temp.name)
        (state / 'deployment.json').write_text(json.dumps({'release': 'planner-old', 'schema': self.manifest['schema']}))
        if pending:
            (state / 'pending-migration.json').write_text(json.dumps(pending))
        return state

    def test_pending_migration_blocks_ordinary_retry(self):
        state = self.deployment_state({'release': 'planner-test', 'schema': 'a'*64, 'status': 'applied'})
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run') as runner:
            with self.assertRaisesRegex(RuntimeError, 'previous migration needs attention'): server.deploy(self.root)
            runner.assert_not_called()

    def test_uncertain_migration_cannot_be_resumed(self):
        state = self.deployment_state({'release': 'planner-test', 'schema': 'a'*64, 'status': 'started'})
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'database') as database:
            with self.assertRaisesRegex(RuntimeError, 'recorded successful migration'):
                server.deploy(self.root, resume_migrated=True)
            database.assert_not_called()

    def test_backup_failure_restarts_previous_services_without_switching(self):
        state = self.deployment_state()
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run') as runner, patch.object(server, 'switch_release') as switch, \
             patch.object(server, 'backup', side_effect=RuntimeError('storage unavailable')):
            with self.assertRaisesRegex(RuntimeError, 'storage unavailable'): server.deploy(self.root)
            runner.assert_any_call('systemctl', 'start', 'planner-api', 'planner-web')
            switch.assert_not_called()

    def test_migration_waits_for_fresh_retained_backup(self):
        state = self.deployment_state()
        (state / 'deployment.json').write_text(json.dumps({'release': 'planner-old', 'schema': 'b'*64}))
        migration = self.root / 'reviewed.sql'; migration.write_text('-- fictional')
        events = []
        def command(*args, **kwargs):
            if args[:2] == ('systemctl', 'stop'): events.append('stop')
        def sql(action, *args, **kwargs):
            if action == 'migrate': events.append('migration')
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'verify_release', return_value=self.manifest), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run', side_effect=command), patch.object(server, 'database', side_effect=sql), \
             patch.object(server, 'preflight_retained_migration'), \
             patch.object(server, 'retaining_preupgrade_backup', side_effect=lambda _: events.append('fresh-retained-backup')), \
             patch.object(server.shutil, 'chown'), \
             patch.object(server.os, 'link', side_effect=lambda src, dst, **kwargs: server.shutil.copyfile(src, dst)), \
             patch.object(server, 'units'), patch.object(server, 'backup') as ordinary_backup, patch.object(server, 'switch_release'), \
             patch.object(server, 'health'):
            server.deploy(self.root, migration=migration)
        self.assertEqual(events[:3], ['stop', 'fresh-retained-backup', 'migration'])
        ordinary_backup.assert_not_called()

    def test_unreviewed_migration_file_fails_preflight(self):
        migration = self.root / 'reviewed.sql'; migration.write_text('-- altered')
        schemas = types.SimpleNamespace(LEGACY_SCHEMA='b'*64, CURRENT_SCHEMA='a'*64)
        with patch.dict(sys.modules, {'retained_preupgrade': schemas}):
            with self.assertRaisesRegex(RuntimeError, 'reviewed migration'):
                server.preflight_retained_migration(self.root, migration, {'schema': 'b'*64}, {'schema': 'a'*64})

    def test_put_preserves_previous_state_before_replacement(self):
        target = self.root / 'deployment.json'; target.write_text('old state')
        with patch.object(server.shutil, 'chown'), \
             patch.object(server.os, 'link', side_effect=lambda src, dst, **kwargs: server.shutil.copyfile(src, dst)):
            server.put(target, 'new state')
        saved = list(self.root.glob('.deployment.json.retained-*'))
        self.assertEqual(target.read_text(), 'new state')
        self.assertEqual(len(saved), 1)
        self.assertEqual(saved[0].read_text(), 'old state')

    def test_failed_retained_backup_stops_migration_and_restarts_old_services(self):
        state = self.deployment_state()
        (state / 'deployment.json').write_text(json.dumps({'release': 'planner-old', 'schema': 'b'*64}))
        migration = self.root / 'reviewed.sql'; migration.write_text('-- fictional')
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'verify_release', return_value=self.manifest), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run') as runner, patch.object(server, 'database') as database, \
             patch.object(server, 'preflight_retained_migration'), \
             patch.object(server, 'switch_release') as switch, \
             patch.object(server, 'retaining_preupgrade_backup', side_effect=RuntimeError('backup failed')):
            with self.assertRaisesRegex(RuntimeError, 'backup failed'): server.deploy(self.root, migration=migration)
            runner.assert_any_call('systemctl', 'start', 'planner-api', 'planner-web')
            database.assert_not_called(); switch.assert_not_called()
            self.assertFalse((state / 'pending-migration.json').exists())

    def test_application_health_failure_rolls_back(self):
        state = self.deployment_state()
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run'), patch.object(server, 'database'), patch.object(server, 'units'), \
             patch.object(server, 'backup'), patch.object(server, 'switch_release') as switch, \
             patch.object(server, 'health', side_effect=RuntimeError('unhealthy')):
            with self.assertRaisesRegex(RuntimeError, 'previous application release was restarted'): server.deploy(self.root)
            self.assertEqual(switch.call_args_list[-1].args, (server.INSTALL / 'releases/planner-old',))
            self.assertEqual(json.loads((state / 'deployment.json').read_text())['release'], 'planner-old')

    def test_resumed_migration_never_runs_sql_migration_again_or_rolls_back(self):
        state = self.deployment_state({'release': 'planner-test', 'schema': 'a'*64, 'status': 'applied'})
        with patch.object(server, 'STATE', state), patch.object(server, 'stage', return_value=self.root), \
             patch.object(server, 'read_config', return_value={'hostname': 'planner.example.ts.net', 'backupRemote': 'personal:backup'}), \
             patch.object(server, 'run'), patch.object(server, 'database') as database, patch.object(server, 'units'), \
             patch.object(server, 'backup'), patch.object(server, 'switch_release') as switch, \
             patch.object(server, 'health', side_effect=RuntimeError('unhealthy')):
            with self.assertRaisesRegex(RuntimeError, 'Services remain stopped'):
                server.deploy(self.root, resume_migrated=True)
            self.assertNotIn('migrate', [call.args[0] for call in database.call_args_list])
            self.assertEqual(len(switch.call_args_list), 1)
            self.assertTrue((state / 'pending-migration.json').exists())


if __name__ == '__main__': unittest.main()
