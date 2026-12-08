"""Check archive streaming and failure boundaries with fictional files only."""
import hashlib
import importlib.util
import os
import sys
import tarfile
import unittest
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('retained_archive', ROOT / 'deploy/retained_archive.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
FAKE_AGE = (sys.executable, '-c', 'import shutil,sys; shutil.copyfileobj(sys.stdin.buffer,sys.stdout.buffer)')
FAILING_AGE = (sys.executable, '-c', 'import sys; sys.stdin.buffer.read(); sys.exit(3)')


class RetainedArchive(unittest.TestCase):
    def setUp(self):
        self.directory = ROOT / 'tmp' / ('retained-archive-tests-' + uuid.uuid4().hex)
        self.directory.mkdir(mode=0o700, parents=True, exist_ok=False)
        self.recipient = self.directory / 'recipient.txt'
        self.recipient.write_text('fictional recipient')
        self.data = self.directory / 'fixture'
        self.data.mkdir()
        (self.data / 'example.txt').write_text('fictional backup content')

    def test_streams_archive_without_plaintext_staging_and_preserves_existing_output(self):
        output = self.directory / 'backup.age'
        digest = module.encrypted_archive(output, self.recipient, [(self.data, 'fixture')], age_command=FAKE_AGE)
        self.assertEqual(digest, hashlib.sha256(output.read_bytes()).hexdigest())
        with tarfile.open(output, 'r:gz') as archive:
            self.assertEqual(archive.extractfile('fixture/example.txt').read(), b'fictional backup content')
        before = output.read_bytes()
        with self.assertRaises(FileExistsError):
            module.encrypted_archive(output, self.recipient, [(self.data, 'fixture')], age_command=FAKE_AGE)
        self.assertEqual(output.read_bytes(), before)
        self.assertEqual({p.name for p in self.directory.iterdir()}, {'recipient.txt', 'fixture', 'backup.age'})
        if os.name != 'nt':
            self.assertEqual(output.stat().st_mode & 0o077, 0)

    def test_rejects_unsafe_or_overlapping_names(self):
        for name in ('../escape', '/absolute', 'x/../y', 'x\\y', '.', 'x//y'):
            with self.subTest(name=name), self.assertRaises(ValueError):
                module.encrypted_archive(self.directory / 'invalid.age', self.recipient,
                                         [(self.data, name)], age_command=FAKE_AGE)
        with self.assertRaises(ValueError):
            module.encrypted_archive(self.directory / 'overlap.age', self.recipient,
                                     [(self.data, 'fixture'), (self.data, 'fixture/child')], age_command=FAKE_AGE)

    def test_failure_retains_partial_output(self):
        output = self.directory / 'partial.age'
        with self.assertRaises(RuntimeError):
            module.encrypted_archive(output, self.recipient, [(self.data, 'fixture')], age_command=FAILING_AGE)
        self.assertTrue(output.exists())
        self.assertTrue((self.data / 'example.txt').exists())

    @unittest.skipIf(os.name == 'nt', 'Creating symlinks requires extra Windows privileges')
    def test_rejects_links_inside_source(self):
        (self.data / 'link').symlink_to(self.recipient)
        output = self.directory / 'linked.age'
        with self.assertRaises(ValueError):
            module.encrypted_archive(output, self.recipient, [(self.data, 'fixture')], age_command=FAKE_AGE)
        self.assertTrue(output.exists())
        self.assertTrue(self.recipient.exists())


if __name__ == '__main__':
    unittest.main(verbosity=2)
