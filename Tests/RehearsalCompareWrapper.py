"""Linux checks for comparison-kit integrity; no SQL or personal data is involved."""
import hashlib
import importlib.util
import json
import os
import sys
import tempfile
import unittest
from pathlib import Path

if sys.platform == 'win32':
    raise SystemExit('Comparison wrapper checks run on Linux.')

ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('comparison_wrapper', ROOT / 'deploy/rehearsal/compare_copy_rehearsal.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def kit():
    directory = Path(tempfile.mkdtemp(prefix='planner-comparison-kit-'))
    os.chmod(directory, 0o700)
    entry = directory / 'compare/Planner.RehearsalCompare.dll'
    entry.parent.mkdir(mode=0o700)
    entry.write_bytes(b'fixture')
    manifest = json.dumps({'files': {entry.relative_to(directory).as_posix(): hashlib.sha256(b'fixture').hexdigest()}}).encode()
    (directory / 'manifest.json').write_bytes(manifest)
    return directory, hashlib.sha256(manifest).hexdigest()


class ComparisonWrapper(unittest.TestCase):
    def test_verified_kit(self):
        directory, digest = kit()
        module.verify_kit(directory, digest, owner=os.getuid())

    def test_tampering_and_unexpected_file(self):
        for name in ('compare/Planner.RehearsalCompare.dll', 'unexpected'):
            directory, digest = kit()
            (directory / name).write_bytes(b'changed')
            with self.assertRaises(ValueError):
                module.verify_kit(directory, digest, owner=os.getuid())

    def test_link_and_nonprivate_kit(self):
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
