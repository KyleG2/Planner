"""Exercise retained-backup composition with fictional files and local fake commands."""
import importlib.util
import json
import sys
import tarfile
import unittest
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]


def load(name, file):
    spec = importlib.util.spec_from_file_location(name, ROOT / 'deploy' / file)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


finish = load('retained_finish', 'retained_backup_finish.py')
archive = load('retained_archive_test', 'retained_archive.py')
verify = load('retained_verify_test', 'retained_backup_verify.py')
FAKE_AGE = (sys.executable, '-c', 'import shutil,sys; shutil.copyfileobj(sys.stdin.buffer,sys.stdout.buffer)')
FAKE_RCLONE = (sys.executable, '-c', '''import pathlib,sys
args=sys.argv[sys.argv.index('--')+1:]
if sys.argv[1]=='copyto':
    with pathlib.Path(args[1]).open('xb') as out: out.write(pathlib.Path(args[0]).read_bytes())
elif sys.argv[1]=='cat':
    sys.stdout.buffer.write(pathlib.Path(args[0]).read_bytes())
else: sys.exit(3)
''')
FAILED_RCLONE = (sys.executable, '-c', 'import sys; sys.exit(3)')
NAME = 'planner-retained-20261208T150958Z-0123456789ab.tar.age'


class RetainedBackupFinish(unittest.TestCase):
    def setUp(self):
        self.base = ROOT / 'tmp' / ('retained-finish-tests-' + uuid.uuid4().hex)
        self.base.mkdir(mode=0o700, parents=True, exist_ok=False)
        self.raw = self.base / 'fictional.bak'; self.raw.write_bytes(b'fictional sql backup')
        self.recipient = self.base / 'recipient'; self.recipient.write_text('fictional recipient')
        self.config = self.base / 'config'; self.config.write_text('fictional config')
        self.directories = {}
        for name in ('output', 'remote', 'etc', 'state', 'release'):
            directory = self.base / name
            directory.mkdir(mode=0o700)
            self.directories[name] = directory
        for name in ('etc', 'state', 'release'):
            (self.directories[name] / 'fixture.txt').write_text('fictional ' + name)

    def run_finish(self, rclone=FAKE_RCLONE, validate_sources=None):
        return finish.finish_retained_backup(raw=self.raw, output_dir=self.directories['output'], archive_name=NAME,
            recipient=self.recipient, config=self.config, remote_base=str(self.directories['remote']),
            etc=self.directories['etc'], state=self.directories['state'], release=self.directories['release'],
            schema='a' * 64, inventory={'Planning.Routines': 2}, archive_builder=archive.encrypted_archive,
            remote_verifier=verify.verify_remote_archive, age_command=FAKE_AGE, rclone_command=rclone,
            validate_sources=validate_sources)

    def test_success_retains_sources_archive_remote_and_receipt(self):
        result = self.run_finish()
        self.assertTrue(Path(result['archive']).is_file())
        self.assertTrue((self.directories['output'] / 'metadata.json').is_file())
        self.assertTrue((self.directories['output'] / 'inventory.json').is_file())
        self.assertTrue((self.directories['output'] / 'receipt.json').is_file())
        self.assertTrue((self.directories['remote'] / NAME).is_file())
        self.assertTrue(self.raw.is_file())
        # The fake age command copies its input, allowing us to inspect the tar.
        # A real recovery also needs the standalone inventory file.
        with tarfile.open(result['archive'], 'r:gz') as recovered:
            inventory = json.load(recovered.extractfile('database/inventory.json'))
            self.assertEqual(inventory, {'Planning.Routines': 2})
        with self.assertRaises(ValueError):
            self.run_finish()

    def test_upload_failure_retains_archive_without_success_receipt(self):
        with self.assertRaises(RuntimeError):
            self.run_finish(FAILED_RCLONE)
        self.assertTrue((self.directories['output'] / NAME).is_file())
        self.assertTrue((self.directories['output'] / 'metadata.json').is_file())
        self.assertFalse((self.directories['output'] / 'receipt.json').exists())
        self.assertTrue(self.raw.is_file())

    def test_changed_sources_stop_before_upload_and_retain_archive(self):
        with self.assertRaises(ValueError):
            self.run_finish(validate_sources=lambda: False)
        self.assertTrue((self.directories['output'] / NAME).is_file())
        self.assertFalse((self.directories['output'] / 'receipt.json').exists())
        self.assertFalse((self.directories['remote'] / NAME).exists())


if __name__ == '__main__':
    unittest.main(verbosity=2)
