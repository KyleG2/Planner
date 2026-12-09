"""Ensure the review candidate differs only at its reviewed target boundary."""
import hashlib
import importlib.util
import subprocess
import sys
import unittest
import uuid
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('upgrade_candidate', ROOT / 'PlannerDb/Scripts/BuildPersonalUpgradeCandidate.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class PersonalUpgradeCandidate(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.directory = ROOT / 'tmp' / ('upgrade-candidate-tests-' + uuid.uuid4().hex)
        cls.directory.mkdir(mode=0o700, parents=True, exist_ok=False)
        cls.copy = cls.directory / 'copy.sql'
        result = subprocess.run([sys.executable, str(ROOT / 'PlannerDb/Scripts/BuildPersonalRehearsal.py'),
                                 '--output', str(cls.copy)], capture_output=True, text=True, timeout=30)
        if result.returncode:
            raise RuntimeError('Could not generate the synthetic copy-only source.')

    def test_candidate_changes_only_header_and_target_guard(self):
        source = self.copy.read_bytes()
        candidate = module.candidate_from_copy(source).decode('utf-8')
        self.assertIn(module.CANDIDATE_GUARD, candidate)
        self.assertNotIn(module.COPY_GUARD, candidate)
        recovered = candidate.replace(module.CANDIDATE_HEADER, module.COPY_HEADER, 1).replace(
            module.CANDIDATE_GUARD, module.COPY_GUARD, 1).encode('utf-8')
        self.assertEqual(hashlib.sha256(recovered).hexdigest(), module.PINNED_COPY)
        self.assertEqual(recovered, source)

    def test_rejects_changed_source(self):
        with self.assertRaises(ValueError):
            module.candidate_from_copy(self.copy.read_bytes() + b'-- altered')

    def test_never_overwrites_existing_output(self):
        target = self.directory / 'existing.sql'
        target.write_text('keep this existing file')
        result = subprocess.run([sys.executable, str(ROOT / 'PlannerDb/Scripts/BuildPersonalUpgradeCandidate.py'),
                                 '--output', str(target)], capture_output=True, text=True, timeout=30)
        self.assertNotEqual(result.returncode, 0)
        self.assertEqual(target.read_text(), 'keep this existing file')


if __name__ == '__main__':
    unittest.main(verbosity=2)
