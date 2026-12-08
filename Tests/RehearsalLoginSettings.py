"""Test that rehearsal setup handles fictional settings without exposing or overwriting them."""
import importlib.util
import os
import sys
import tempfile
import types
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

if sys.platform == 'win32':
    for name in ('fcntl', 'grp', 'pwd'):
        sys.modules[name] = types.ModuleType(name)
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('login_settings', ROOT / 'deploy/rehearsal/prepare_login_settings.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class LoginSettingsPreparation(unittest.TestCase):
    def test_config_is_sent_on_stdin_and_error_does_not_echo_it(self):
        secret = 'fictional-secret-for-this-test'
        calls = []

        def runner(command, **kwargs):
            calls.append((command, kwargs))
            return SimpleNamespace(returncode=1, stdout=b'', stderr=secret.encode())

        with patch.object(module.subprocess, 'run', runner), self.assertRaises(ValueError) as error:
            module.validate_config(Path('/fake-kit'), 'Planner_Rehearsal_20261208_013709_AppTest',
                                   'web', {'secret': secret})
        self.assertNotIn(secret, str(error.exception))
        self.assertNotIn(secret, str(calls[0][0]))
        self.assertIn(secret.encode(), calls[0][1]['input'])

    @unittest.skipIf(sys.platform == 'win32', 'Unix no-follow and exclusive creation are checked on Linux')
    def test_create_new_preserves_existing_file_and_rejects_link(self):
        with tempfile.TemporaryDirectory() as temporary:
            directory = Path(temporary)
            existing = directory / 'existing'
            existing.write_text('original')
            with self.assertRaises(FileExistsError):
                module.create_new(existing, 'replacement')
            self.assertEqual(existing.read_text(), 'original')
            linked = directory / 'linked'
            linked.symlink_to(existing)
            with self.assertRaises(OSError):
                module.create_new(linked, 'replacement')
            self.assertEqual(existing.read_text(), 'original')
            created = directory / 'new'
            module.create_new(created, 'fictional')
            self.assertEqual(created.read_text(), 'fictional')
            self.assertEqual(created.stat().st_mode & 0o077, 0)


if __name__ == '__main__':
    unittest.main(verbosity=2)
