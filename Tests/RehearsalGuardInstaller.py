"""Linux-only tests for the isolated rehearsal reboot-guard installer; no services are changed."""
import importlib.util
import os
import stat
import sys
import tempfile
import unittest
from pathlib import Path

if sys.platform == 'win32':
    raise SystemExit('Rehearsal guard installer checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('guard_installer', ROOT / 'deploy/rehearsal/install_test_guard.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
STAMP = '20261208_013709'
HASH = 'a' * 64


class GuardInstaller(unittest.TestCase):
    def test_unit_is_narrow_retryable_and_enabled_on_boot(self):
        text = module.guard_unit(module.EXPECTED_KIT, HASH, STAMP)
        self.assertIn('After=mssql-server.service', text)
        self.assertIn('Restart=on-failure', text)
        self.assertIn('WantedBy=multi-user.target', text)
        self.assertIn('stop_test_services.py ' + HASH + ' ' + STAMP, text)
        self.assertNotIn('planner-web.service', text)
        self.assertNotIn('planner-api.service', text)

    def test_unit_rejects_untrusted_paths_and_arguments(self):
        for kit, digest, stamp in ((Path('/tmp/other'), HASH, STAMP),
                                   (module.EXPECTED_KIT, 'bad', STAMP),
                                   (module.EXPECTED_KIT, HASH, '../planner-web')):
            with self.subTest(kit=kit, digest=digest, stamp=stamp), self.assertRaises(ValueError):
                module.guard_unit(kit, digest, stamp)

    def test_write_new_does_not_overwrite_or_follow_links(self):
        directory = Path(tempfile.mkdtemp(prefix='planner-guard-installer-'))
        path = directory / 'unit'
        module.write_new(path, 'fixture', 0o600)
        self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o600)
        with self.assertRaises(FileExistsError):
            module.write_new(path, 'changed', 0o600)
        self.assertEqual(path.read_text(), 'fixture')
        link = directory / 'link'
        link.symlink_to(path)
        with self.assertRaises(OSError):
            module.write_new(link, 'changed', 0o600)
        self.assertEqual(path.read_text(), 'fixture')


if __name__ == '__main__':
    unittest.main(verbosity=2)
