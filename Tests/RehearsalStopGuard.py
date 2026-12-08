"""Linux-only tests for the isolated rehearsal shutdown guard; no services or SQL are touched."""
import hashlib
import importlib.util
import json
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from types import SimpleNamespace
from unittest.mock import patch

if sys.platform == 'win32':
    raise SystemExit('Rehearsal shutdown guard checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('stop_guard', ROOT / 'deploy/rehearsal/stop_test_services.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
STAMP = '20261208_013709'


def kit():
    directory = Path(tempfile.mkdtemp(prefix='planner-stop-guard-'))
    os.chmod(directory, 0o700)
    entries = {
        'stop_test_services.py': b'guard fixture',
        'runtime/Planner.RehearsalLoginGuard.dll': b'dll fixture',
        'runtime/Planner.RehearsalLoginGuard.deps.json': b'deps fixture',
        'runtime/Planner.RehearsalLoginGuard.runtimeconfig.json': b'runtime fixture',
    }
    for name, contents in entries.items():
        path = directory / name
        path.parent.mkdir(mode=0o700, parents=True, exist_ok=True)
        path.write_bytes(contents)
        os.chmod(path, 0o600)
    manifest = json.dumps({'files': {name: hashlib.sha256(value).hexdigest() for name, value in entries.items()}}).encode()
    (directory / 'manifest.json').write_bytes(manifest)
    os.chmod(directory / 'manifest.json', 0o600)
    return directory, hashlib.sha256(manifest).hexdigest()


class StopGuard(unittest.TestCase):
    def test_manifest_rejects_tampering_and_links(self):
        directory, expected = kit()
        with patch.object(module, 'verify_ancestors'):
            module.verify_kit(directory, expected, owner=os.getuid())
            (directory / 'runtime/Planner.RehearsalLoginGuard.dll').write_bytes(b'changed')
            with self.assertRaises(ValueError):
                module.verify_kit(directory, expected, owner=os.getuid())
            directory, expected = kit()
            (directory / 'link').symlink_to(directory / 'manifest.json')
            with self.assertRaises(ValueError):
                module.verify_kit(directory, expected, owner=os.getuid())

    def test_untrusted_ancestor_is_rejected(self):
        directory = Path(tempfile.mkdtemp(prefix='planner-untrusted-ancestor-'))
        os.chmod(directory, 0o777)
        with self.assertRaises(ValueError):
            module.verify_ancestors(directory)

    def test_stops_only_expected_units_with_matching_description(self):
        calls = []
        units = dict(module.service_names(STAMP))

        def runner(command, **kwargs):
            calls.append(command)
            if command[1] == 'show' and command[3] == '-p':
                value = 'loaded' if command[4] == 'LoadState' else units[command[2]]
                return SimpleNamespace(returncode=0, stdout=value + '\n')
            return SimpleNamespace(returncode=0, stdout='')

        self.assertTrue(module.stop_managed_services(STAMP, runner))
        stopped = [command[2] for command in calls if command[1] == 'stop']
        self.assertEqual(stopped, list(units))
        self.assertNotIn('planner-web.service', stopped)
        self.assertNotIn('planner-api.service', stopped)

    def test_mismatched_unit_is_not_stopped_and_failure_is_reported(self):
        calls = []

        def runner(command, **kwargs):
            calls.append(command)
            if command[1] == 'show' and command[4] == 'LoadState':
                return SimpleNamespace(returncode=0, stdout='loaded\n')
            if command[1] == 'show':
                return SimpleNamespace(returncode=0, stdout='unrelated service\n')
            return SimpleNamespace(returncode=0, stdout='')

        self.assertFalse(module.stop_managed_services(STAMP, runner))
        self.assertFalse(any(command[1] == 'stop' for command in calls))
        with self.assertRaises(ValueError):
            module.service_names('../planner-web')


if __name__ == '__main__':
    unittest.main(verbosity=2)
