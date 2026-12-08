"""Test encrypted archive comparison with fictional local streams."""
import hashlib
import importlib.util
import sys
import unittest
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('retained_backup_verify', ROOT / 'deploy/retained_backup_verify.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
FAKE_RCLONE = (sys.executable, '-c', 'import pathlib,sys; sys.stdout.buffer.write(pathlib.Path(sys.argv[-1]).read_bytes())')
FAILED_RCLONE = (sys.executable, '-c', 'import sys; sys.exit(3)')


class RetainedBackupVerify(unittest.TestCase):
    def setUp(self):
        self.directory = ROOT / 'tmp' / ('retained-verify-tests-' + uuid.uuid4().hex)
        self.directory.mkdir(mode=0o700, parents=True, exist_ok=False)
        self.local = self.directory / 'local.age'
        self.remote = self.directory / 'remote.age'
        self.config = self.directory / 'config'
        self.local.write_bytes(b'fictional encrypted archive')
        self.remote.write_bytes(self.local.read_bytes())
        self.config.write_text('fictional config')

    def verify(self, command=FAKE_RCLONE):
        return module.verify_remote_archive(self.local, str(self.remote), self.config, rclone_command=command)

    def test_matching_stream_passes_without_creating_or_removing_files(self):
        self.assertEqual(self.verify(), hashlib.sha256(self.local.read_bytes()).hexdigest())
        self.assertEqual({p.name for p in self.directory.iterdir()}, {'local.age', 'remote.age', 'config'})

    def test_changed_or_longer_remote_is_rejected(self):
        for data in (b'fictional encrypted archivE', b'short', b'longer' * 20):
            self.remote.write_bytes(data)
            with self.subTest(data=data), self.assertRaises(ValueError):
                self.verify()
            self.assertTrue(self.local.exists())
            self.assertTrue(self.remote.exists())

    def test_remote_failure_is_not_reported_as_success(self):
        with self.assertRaises(RuntimeError):
            self.verify(FAILED_RCLONE)
        self.assertTrue(self.local.exists())

    def test_rejects_invalid_location(self):
        with self.assertRaises(ValueError):
            module.verify_remote_archive(self.local, 'remote\ninvalid', self.config, rclone_command=FAKE_RCLONE)


if __name__ == '__main__':
    unittest.main(verbosity=2)
