import hashlib
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location('retention_inventory', Path(__file__).resolve().parents[1] / 'deploy/retention_inventory.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


class InventoryTests(unittest.TestCase):
    def test_verified_receipt_and_local_bytes_and_unknowns(self):
        with tempfile.TemporaryDirectory() as directory:
            base=Path(directory); folder=base/'verified'; folder.mkdir()
            archive='planner-retained-20261209T045135Z-2ab57a23e9ee.tar.age'
            file=folder/archive; file.write_bytes(b'encrypted fixture')
            sha=hashlib.sha256(file.read_bytes()).hexdigest()
            receipt=folder/'receipt.json'; receipt.write_text(json.dumps({'archive':archive,'archiveSha256':sha}))
            for path in (file,receipt): path.chmod(0o600)
            legacy='planner-20261101T030301Z-8ca0ac.tar.age'
            result=module.inventory(base,[archive,legacy],'2026-12-09T06:00:00Z')
            rows={r['id']:r for r in result['backups']}
            self.assertTrue(rows[archive]['verified'])
            self.assertFalse(rows[legacy]['verified'])
            file.write_bytes(b'changed')
            rows={r['id']:r for r in module.inventory(base,[archive,legacy],'2026-12-09T06:00:00Z')['backups']}
            self.assertFalse(rows[archive]['verified'])

    def test_invalid_remote_names_fail_closed(self):
        with tempfile.TemporaryDirectory() as directory:
            with self.assertRaises(ValueError): module.inventory(directory,['../escape'],'2026-12-09T00:00:00Z')


if __name__ == '__main__': unittest.main()
