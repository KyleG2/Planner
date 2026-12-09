"""Test the pre-upgrade backup sequence using fictional local files and callbacks."""
import importlib.util
import hashlib
import json
import sys
import tarfile
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('retained_preupgrade_test', ROOT / 'deploy/retained_preupgrade.py')
workflow = importlib.util.module_from_spec(spec)
spec.loader.exec_module(workflow)


class RetainedPreupgradeTests(unittest.TestCase):
    def setUp(self):
        (ROOT / 'tmp').mkdir(exist_ok=True)
        self.temporary = tempfile.TemporaryDirectory(prefix='retained-', dir=ROOT / 'tmp')
        self.addCleanup(self.temporary.cleanup)
        self.root = Path(self.temporary.name)
        self.old = self.root / 'old'; self.old.mkdir()
        self.release = self.root / 'new'; self.release.mkdir()
        self.current = self.root / 'current'; self.current.mkdir()
        # Windows may not permit unprivileged symlink creation. Model only this
        # trusted release pointer; ordinary fixture paths still use real checks.
        original_is_symlink, original_resolve = Path.is_symlink, Path.resolve
        # Start patches explicitly so cleanup always restores the original methods.
        self._is_link = patch.object(Path, 'is_symlink', lambda path: path == self.current or original_is_symlink(path))
        self._resolve = patch.object(Path, 'resolve', lambda path, *a, **k: self.old if path == self.current else original_resolve(path, *a, **k))
        self._is_link.start(); self.addCleanup(self._is_link.stop)
        self._resolve.start(); self.addCleanup(self._resolve.stop)
        self.etc = self.root / 'etc'; self.etc.mkdir()
        self.state = self.root / 'state'; self.state.mkdir()
        self.backups = self.root / 'backup'; self.backups.mkdir(mode=0o700)
        (self.etc / 'settings').write_text('fictional')
        (self.state / 'keys').write_text('fictional')
        (self.old / 'app').write_text('fictional')
        self.events = []
        self.patcher = patch.object(workflow, 'LEGACY_RELEASE', self.old)
        self.patcher.start(); self.addCleanup(self.patcher.stop)

    def verify(self, path):
        self.events.append('verify-old' if path == self.current else 'verify-new')
        return {'schema': workflow.LEGACY_SCHEMA, 'files': {name: 'x' for name in (
            'retained-restore/Planner.RehearsalRestore.dll', 'retained-integrity/Planner.RehearsalIntegrity.dll',
            'ops/retained_preupgrade.py', 'ops/retained_archive.py', 'ops/retained_backup_verify.py',
            'ops/retained_backup_finish.py', 'ops/run_copy_rehearsal.py')}}

    def restore(self, release):
        self.events.append('fresh-backup-and-restore')
        raw = self.root / 'fresh.bak'; raw.write_bytes(b'fictional backup')
        return raw, 'restricted-copy'

    def integrity(self, release, target):
        self.events.append('check-restored-copy')
        self.assertEqual(target, 'restricted-copy')
        return {'Planning.Routines': 2}

    def finish(self, **options):
        self.events.append('encrypt-upload-verify')
        self.assertTrue(options['validate_sources']())
        self.assertEqual(options['inventory'], {'Planning.Routines': 2})
        archive = options['output_dir'] / options['archive_name']; archive.write_bytes(b'fixture archive')
        archive_hash = hashlib.sha256(archive.read_bytes()).hexdigest()
        raw_hash = hashlib.sha256(options['raw'].read_bytes()).hexdigest()
        (options['output_dir'] / 'receipt.json').write_text(json.dumps({
            'archive': archive.name, 'archiveSha256': archive_hash,
            'databaseSha256': raw_hash, 'schema': options['schema']}))
        return {'archive': str(archive), 'archiveSha256': archive_hash, 'databaseSha256': raw_hash}

    def run_workflow(self, **overrides):
        args = dict(release=self.release, current=self.current, etc=self.etc, state=self.state,
                    backups=self.backups, remote='personal:PlannerBackups', verify_release=self.verify,
                    restore=self.restore, integrity=self.integrity, finish=self.finish)
        args.update(overrides)
        return workflow.make_backup(**args)

    def test_fresh_restore_integrity_and_remote_verification_are_ordered(self):
        self.run_workflow()
        self.assertEqual(self.events, ['verify-old', 'verify-new', 'fresh-backup-and-restore',
                                       'check-restored-copy', 'encrypt-upload-verify'])
        self.assertEqual((self.root / 'fresh.bak').read_bytes(), b'fictional backup')

    def test_failed_restore_or_integrity_never_uploads(self):
        for step in ('restore', 'integrity'):
            self.events.clear()
            def fail(*args): raise RuntimeError('fixture failure')
            with self.assertRaisesRegex(RuntimeError, 'fixture failure'):
                self.run_workflow(**{step: fail})
            self.assertNotIn('encrypt-upload-verify', self.events)

    def test_source_change_is_detected_before_upload(self):
        def finish(**options):
            (self.etc / 'settings').write_text('modified')
            self.assertFalse(options['validate_sources']())
            raise RuntimeError('changed source')
        with self.assertRaisesRegex(RuntimeError, 'changed source'):
            self.run_workflow(finish=finish)

    def test_capacity_check_may_refresh_configuration_before_snapshot(self):
        config = self.etc / 'rclone.conf'
        config.write_text('expired fictional token')
        def preflight(**options):
            self.events.append('capacity-check-and-token-refresh')
            self.assertEqual(options['config'], config)
            config.write_text('refreshed fictional token')
        self.run_workflow(preflight=preflight)
        self.assertEqual(self.events[-2:], ['capacity-check-and-token-refresh', 'encrypt-upload-verify'])

    def test_failed_capacity_check_prevents_archive_and_upload(self):
        def fail(**options): raise RuntimeError('fictional capacity failure')
        with self.assertRaisesRegex(RuntimeError, 'capacity failure'):
            self.run_workflow(preflight=fail)
        self.assertNotIn('encrypt-upload-verify', self.events)

    def test_missing_tool_blocks_before_creating_backup(self):
        with self.assertRaisesRegex(RuntimeError, 'lacks'):
            self.run_workflow(verify_release=lambda path: {'schema': workflow.LEGACY_SCHEMA, 'files': {}})
        self.assertFalse((self.root / 'fresh.bak').exists())

    def test_success_without_receipt_is_rejected(self):
        with self.assertRaisesRegex(RuntimeError, 'verified receipt'):
            self.run_workflow(finish=lambda **kwargs: {'archiveSha256': 'a' * 64})

    def test_invalid_remote_blocks_before_creating_backup(self):
        with self.assertRaisesRegex(RuntimeError, 'destination'):
            self.run_workflow(remote='personal:../unsafe')
        self.assertFalse((self.root / 'fresh.bak').exists())

    def test_current_schema_uses_current_release_for_retained_backup(self):
        def verify(path):
            data = self.verify(path)
            data['schema'] = workflow.CURRENT_SCHEMA
            return data
        self.run_workflow(verify_release=verify, source_release=self.old, source_schema=workflow.CURRENT_SCHEMA)
        self.assertIn('encrypt-upload-verify', self.events)

    def test_sequence_composes_with_archive_and_remote_verification(self):
        def load(name):
            spec = importlib.util.spec_from_file_location(name, ROOT / 'deploy' / (name + '.py'))
            module = importlib.util.module_from_spec(spec); spec.loader.exec_module(module)
            return module
        archive, finish, verify = (load(name) for name in
            ('retained_archive', 'retained_backup_finish', 'retained_backup_verify'))
        (self.etc / 'backup-recipient.txt').write_text('fictional recipient')
        (self.etc / 'rclone.conf').write_text('fictional config')
        remote = self.root / 'remote'; remote.mkdir()
        fake_age = (sys.executable, '-c', 'import shutil,sys; shutil.copyfileobj(sys.stdin.buffer,sys.stdout.buffer)')
        fake_rclone = (sys.executable, '-c', '''import pathlib,sys
args=sys.argv[sys.argv.index('--')+1:]
if sys.argv[1]=='copyto':
    with pathlib.Path(args[1]).open('xb') as out: out.write(pathlib.Path(args[0]).read_bytes())
elif sys.argv[1]=='cat': sys.stdout.buffer.write(pathlib.Path(args[0]).read_bytes())
else: sys.exit(3)
''')
        def finish_local(**arguments):
            arguments['remote_base'] = str(remote)
            return finish.finish_retained_backup(**arguments, archive_builder=archive.encrypted_archive,
                remote_verifier=verify.verify_remote_archive, age_command=fake_age, rclone_command=fake_rclone)
        result = self.run_workflow(finish=finish_local)
        output = Path(result['archive'])
        self.assertTrue(output.is_file())
        self.assertEqual(output.read_bytes(), (remote / output.name).read_bytes())
        self.assertTrue((output.parent / 'receipt.json').is_file())
        with tarfile.open(output, 'r:gz') as saved:
            self.assertEqual(saved.extractfile('database/PlannerDb.bak').read(), b'fictional backup')
            self.assertEqual(json.load(saved.extractfile('database/inventory.json')), {'Planning.Routines': 2})


if __name__ == '__main__': unittest.main()
