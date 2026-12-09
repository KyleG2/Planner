"""Database-free checks that rehearsal tools fail closed before contacting SQL."""
import os
import hashlib
import subprocess
import sys
import unittest
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
WORK = ROOT / 'tmp' / ('rehearsal-guards-' + uuid.uuid4().hex)
WORK.mkdir(mode=0o700, parents=True, exist_ok=False)
TARGET = 'Planner_Rehearsal_20261207_230000_CopyTest'
CONNECTION = 'Server=remote.example;User ID=fake;Password=fake;Encrypt=True;TrustServerCertificate=False'
ENV = dict(os.environ, PLANNER_ADMIN_CONNECTION=CONNECTION, PLANNER_DATABASE='PlannerDb',
           PLANNER_REHEARSAL_WEB_PASSWORD='FictionalWebToken_1234567890abcdefghAa1!',
           PLANNER_REHEARSAL_API_PASSWORD='FictionalApiToken_1234567890abcdefghAa1!',
           PLANNER_REHEARSAL_WEB_SID_SHA256='0' * 64,
           PLANNER_REHEARSAL_API_SID_SHA256='1' * 64)


def tool(name, *args):
    dll = ROOT / 'tools' / name / 'bin' / 'Release' / 'net10.0' / (name + '.dll')
    return subprocess.run(['dotnet', str(dll), *map(str, args)], env=ENV, text=True, capture_output=True, timeout=15)


class RehearsalGuards(unittest.TestCase):
    def test_generated_rehearsal_matches_pinned_runner_hash(self):
        target = WORK / 'generated-rehearsal.sql'
        result = subprocess.run([sys.executable, str(ROOT / 'PlannerDb/Scripts/BuildPersonalRehearsal.py'),
                                 '--output', str(target)], cwd=ROOT, text=True, capture_output=True, timeout=15)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(hashlib.sha256(target.read_bytes()).hexdigest(),
                         '85662c45c6cb2b5698a3a089d93d69c53ce4aadd6b0d49ba669d6cb2374acf18')

    def test_snapshot_refuses_remote_source_without_creating_output(self):
        target = WORK / 'snapshot.dacpac'
        result = tool('Planner.SchemaSnapshot', target)
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse(target.exists())

    def test_restore_refuses_live_database_as_target(self):
        result = tool('Planner.RehearsalRestore', 'PlannerDb', 'PlannerDb', WORK, WORK)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('target name is invalid', result.stderr)

    def test_restore_refuses_remote_sql_before_writing(self):
        result = tool('Planner.RehearsalRestore', 'PlannerDb', TARGET, WORK, WORK)
        self.assertNotEqual(result.returncode, 0)
        self.assertFalse((WORK / 'rehearsal-source.bak').exists())

    def test_migration_refuses_live_database_and_unrecognized_script(self):
        script = WORK / 'unrecognized.sql'
        script.write_text('-- synthetic non-migration', encoding='utf-8')
        live = tool('Planner.RehearsalMigrate', 'PlannerDb', script)
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('restricted rehearsal database', live.stderr)
        tampered = tool('Planner.RehearsalMigrate', TARGET, script)
        self.assertNotEqual(tampered.returncode, 0)
        self.assertIn('checksum does not match', tampered.stderr)

    def test_comparison_refuses_live_database_and_remote_server(self):
        backup = WORK / 'comparison-fixture.bak'
        backup.write_bytes(b'fixture')
        data = WORK / 'comparison-data'
        data.mkdir()
        live = tool('Planner.RehearsalCompare', 'PlannerDb', backup, data)
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalCompare', TARGET, backup, data)
        self.assertNotEqual(remote.returncode, 0)
        self.assertEqual(list(data.iterdir()), [])

    def test_role_inspection_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalPermissions', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('restricted rehearsal copy', live.stderr)
        remote = tool('Planner.RehearsalPermissions', TARGET)
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr)

    def test_application_copy_refuses_live_database_and_remote_server(self):
        backup = WORK / 'app-copy-backup'
        data = WORK / 'app-copy-data'
        backup.mkdir()
        data.mkdir()
        live = tool('Planner.RehearsalAppCopy', 'PlannerDb', backup, data)
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalAppCopy', TARGET, backup, data)
        self.assertNotEqual(remote.returncode, 0)
        self.assertEqual(list(backup.iterdir()), [])
        self.assertEqual(list(data.iterdir()), [])

    def test_app_audit_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalAppAudit', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('separate application rehearsal copy', live.stderr)
        remote = tool('Planner.RehearsalAppAudit', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr)

    def test_test_logins_refuse_live_database(self):
        live = tool('Planner.RehearsalTestLogins', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalTestLogins', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_grant_audit_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalGrantAudit', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalGrantAudit', 'Planner_Rehearsal_20261208_013709_CopyTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_integrity_audit_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalIntegrity', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('baseline', live.stderr.lower())
        remote = tool('Planner.RehearsalIntegrity', 'Planner_Rehearsal_20261208_013709_BaselineTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_test_login_status_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalTestLoginStatus', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalTestLoginStatus', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_login_guard_refuses_live_database_and_remote_server(self):
        live = tool('Planner.RehearsalLoginGuard', 'pin', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalLoginGuard', 'pin', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_sql_probe_refuses_live_database(self):
        live = tool('Planner.RehearsalSqlProbe', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        remote = tool('Planner.RehearsalSqlProbe', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(remote.returncode, 0)
        self.assertIn('local', remote.stderr.lower())

    def test_rehearsal_enable_refuses_live_database_and_missing_timer(self):
        live = tool('Planner.RehearsalEnable', 'PlannerDb')
        self.assertNotEqual(live.returncode, 0)
        self.assertIn('database name is invalid', live.stderr)
        no_timer = tool('Planner.RehearsalEnable', 'Planner_Rehearsal_20261208_013709_AppTest')
        self.assertNotEqual(no_timer.returncode, 0)
        self.assertIn('expiry timer is required', no_timer.stderr)


if __name__ == '__main__':
    unittest.main(verbosity=2)
