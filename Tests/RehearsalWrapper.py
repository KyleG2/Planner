"""Linux-only checks for protected rehearsal kit verification; no SQL is contacted."""
import hashlib
import importlib.util
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

if sys.platform == 'win32':
    raise SystemExit('Rehearsal wrapper checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('rehearsal_wrapper', ROOT / 'deploy/rehearsal/run_copy_rehearsal.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def kit():
    directory = Path(tempfile.mkdtemp(prefix='planner-rehearsal-kit-'))
    os.chmod(directory, 0o700)
    entries = {
        'restore/Planner.RehearsalRestore.dll': b'restore fixture',
        'migrate/Planner.RehearsalMigrate.dll': b'migrate fixture',
        'migration/personal-rehearsal.sql': b'sql fixture',
    }
    for name, contents in entries.items():
        path = directory / name
        path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        path.write_bytes(contents)
    manifest = {'files': {name: hashlib.sha256(contents).hexdigest() for name, contents in entries.items()}}
    data = json.dumps(manifest).encode()
    (directory / 'manifest.json').write_bytes(data)
    return directory, hashlib.sha256(data).hexdigest()


class RehearsalWrapper(unittest.TestCase):
    def test_verified_kit_is_accepted(self):
        directory, digest = kit()
        module.verify_kit(directory, digest, owner=os.getuid())

    def test_tampered_file_and_unexpected_file_are_rejected(self):
        directory, digest = kit()
        (directory / 'restore/Planner.RehearsalRestore.dll').write_bytes(b'changed')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, digest, owner=os.getuid())
        directory, digest = kit()
        (directory / 'unexpected').write_bytes(b'fixture')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, digest, owner=os.getuid())

    def test_symlink_or_public_directory_is_rejected(self):
        directory, digest = kit()
        (directory / 'linked').symlink_to(directory / 'manifest.json')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, digest, owner=os.getuid())
        directory, digest = kit()
        os.chmod(directory, 0o755)
        with self.assertRaises(ValueError):
            module.verify_kit(directory, digest, owner=os.getuid())


if __name__ == '__main__':
    unittest.main(verbosity=2)
