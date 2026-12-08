"""Linux-only tests for the restricted app-copy wrapper; no SQL is contacted."""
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
    raise SystemExit('App-copy wrapper checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('app_copy_wrapper', ROOT / 'deploy/rehearsal/prepare_app_copy.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
REQUIRED = {'prepare_app_copy.py', 'appcopy/Planner.RehearsalAppCopy.dll'}


def kit():
    directory = Path(tempfile.mkdtemp(prefix='planner-appcopy-kit-'))
    os.chmod(directory, 0o700)
    entries = {'prepare_app_copy.py': b'wrapper fixture', 'appcopy/Planner.RehearsalAppCopy.dll': b'fixture'}
    for name, contents in entries.items():
        path = directory / name
        path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        path.write_bytes(contents)
    manifest = json.dumps({'files': {name: hashlib.sha256(value).hexdigest() for name, value in entries.items()}}).encode()
    (directory / 'manifest.json').write_bytes(manifest)
    return directory, hashlib.sha256(manifest).hexdigest()


class AppCopyWrapper(unittest.TestCase):
    def test_verified_kit_and_tamper_checks(self):
        directory, expected = kit()
        module.verify_kit(directory, expected, REQUIRED, owner=os.getuid())
        (directory / 'appcopy/Planner.RehearsalAppCopy.dll').write_bytes(b'changed')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, expected, REQUIRED, owner=os.getuid())
        directory, expected = kit()
        (directory / 'unexpected').write_bytes(b'fixture')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, expected, REQUIRED, owner=os.getuid())
        directory, expected = kit()
        (directory / 'link').symlink_to(directory / 'manifest.json')
        with self.assertRaises(ValueError):
            module.verify_kit(directory, expected, REQUIRED, owner=os.getuid())

    def test_new_private_directories_never_replace_existing(self):
        root = Path(tempfile.mkdtemp(prefix='planner-appcopy-dirs-'))
        backup_base, data_base = root / 'backup', root / 'data'
        backup_base.mkdir(mode=0o700)
        data_base.mkdir(mode=0o700)
        user = pwd.getpwuid(os.getuid())
        original = module.check_directory

        def local_owner(path, owner, private=False):
            return original(path, os.getuid() if owner == 0 else owner, private)

        with patch.object(module, 'BACKUP_BASE', backup_base), patch.object(module, 'DATA_BASE', data_base), \
             patch.object(module, 'RUN_BASE', root), patch.object(module, 'check_directory', side_effect=local_owner), \
             patch.object(module.os, 'chown'):
            paths = module.prepare_directories('20261208_013709', user)
            for path in paths:
                self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o700)
            with self.assertRaises(ValueError):
                module.prepare_directories('20261208_013709', user)


if __name__ == '__main__':
    unittest.main(verbosity=2)
