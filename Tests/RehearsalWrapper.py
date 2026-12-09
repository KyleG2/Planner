"""Linux-only checks for protected rehearsal kit verification; no SQL is contacted."""
import hashlib
import importlib.util
import json
import os
import pwd
import stat
import sys
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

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
    def test_world_readable_sql_parent_gets_private_rehearsal_directories(self):
        root = Path(tempfile.mkdtemp(prefix='planner-rehearsal-dirs-'))
        backup_parent = root / 'backup'
        data_parent = root / 'data'
        backup_parent.mkdir(mode=0o750)
        data_parent.mkdir(mode=0o755)
        backup_base = backup_parent / 'planner-rehearsals'
        data_base = data_parent / 'planner-rehearsals'
        user = pwd.getpwuid(os.getuid())
        original = module.safe_directory

        def local_owner(path, owner, private=False):
            return original(path, os.getuid() if owner == 0 else owner, private)

        with patch.object(module, 'BACKUP_BASE', backup_base), patch.object(module, 'DATA_DIRECTORY', data_parent), \
             patch.object(module, 'DATA_BASE', data_base), patch.object(module, 'safe_directory', side_effect=local_owner), \
             patch.object(module.os, 'chown'):
            target, backup, data = module.create_rehearsal_directories(user)
        self.assertTrue(target.endswith('_CopyTest'))
        for path in (backup_base, data_base, backup, data):
            self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o700)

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
