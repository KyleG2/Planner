"""Linux-only checks for protected, non-overwriting rehearsal credential creation."""
import importlib.util
import json
import os
import re
import stat
import sys
import tempfile
import unittest
from pathlib import Path

if sys.platform == 'win32':
    raise SystemExit('Rehearsal login wrapper checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('test_logins_wrapper', ROOT / 'deploy/rehearsal/prepare_test_logins.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class TestLoginsWrapper(unittest.TestCase):
    def test_credentials_are_distinct_private_and_not_overwritten(self):
        directory = Path(tempfile.mkdtemp(prefix='planner-test-login-'))
        os.chmod(directory, 0o700)
        web, api = module.create_credentials(directory, owner=os.getuid())
        path = directory / 'credentials.private.json'
        self.assertNotEqual(web, api)
        self.assertRegex(web, r'^[A-Za-z0-9_-]{32,80}Aa1!$')
        self.assertRegex(api, r'^[A-Za-z0-9_-]{32,80}Aa1!$')
        self.assertEqual(json.loads(path.read_text()), {'webPassword': web, 'apiPassword': api})
        self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o600)
        with self.assertRaises(FileExistsError):
            module.create_credentials(directory, owner=os.getuid())
        self.assertEqual(json.loads(path.read_text()), {'webPassword': web, 'apiPassword': api})

    def test_nonprivate_directory_and_link_are_rejected(self):
        directory = Path(tempfile.mkdtemp(prefix='planner-test-login-'))
        os.chmod(directory, 0o755)
        with self.assertRaises(ValueError):
            module.create_credentials(directory, owner=os.getuid())
        os.chmod(directory, 0o700)
        destination = directory / 'existing'
        destination.write_text('fixture')
        (directory / 'credentials.private.json').symlink_to(destination)
        with self.assertRaises(OSError):
            module.create_credentials(directory, owner=os.getuid())
        self.assertEqual(destination.read_text(), 'fixture')


if __name__ == '__main__':
    unittest.main(verbosity=2)
