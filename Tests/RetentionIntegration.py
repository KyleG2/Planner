"""Exercise the approval gate and real adapter together with fictional archives only."""
import datetime as dt
import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
from retention_adapter import ArchiveAdapter
from retention_executor import execute, prepare
from retention_inventory import inventory


class IntegrationTests(unittest.TestCase):
    def test_exact_approval_and_changed_remote_fail_closed_then_cleanup_only_fixture(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            base = root / 'backups'; base.mkdir(mode=0o700)
            remote = root / 'remote'; remote.mkdir()
            config = root / 'config'; config.write_text(str(remote)); config.chmod(0o600)
            fake = root / 'rclone.py'
            fake.write_text('''import pathlib,sys\na=sys.argv[1:]\nr=pathlib.Path(pathlib.Path(a[a.index("--config")+1]).read_text())\np=r/a[a.index("--")+1].rsplit("/",1)[-1]\nif a[0]=="cat": sys.stdout.buffer.write(p.read_bytes())\nelif a[0]=="deletefile": p.unlink()\nelse: sys.exit(3)\n''')
            names = [f'planner-retained-{stamp}Z-{suffix * 12}.tar.age' for stamp, suffix in
                     [('20250101T030000','a'), ('20261209T030000','b'), ('20261208T030000','c')]]
            for name in names:
                folder = base / name.removesuffix('.tar.age'); folder.mkdir(mode=0o700)
                content = ('fictional ' + name).encode()
                archive = folder / name; archive.write_bytes(content); archive.chmod(0o600)
                (remote / name).write_bytes(content)
                receipt = folder / 'receipt.json'
                receipt.write_text(json.dumps({'archive': name, 'archiveSha256': hashlib.sha256(content).hexdigest(),
                                               'databaseSha256': 'b'*64, 'schema': 'c'*64}))
                receipt.chmod(0o600)
            now = dt.datetime(2026,12,9,5,tzinfo=dt.timezone.utc)
            snapshot = inventory(base, names, '2026-12-09T04:00:00+00:00')
            prepared = prepare(snapshot)
            self.assertEqual(prepared['actions'], [{'id': names[0], 'location':'local'}, {'id': names[0], 'location':'remote'}])
            adapter = ArchiveAdapter(base, config, 'fixture:backups', command=(sys.executable, str(fake)))
            with self.assertRaises(ValueError): execute(prepared, snapshot, 'incorrect', adapter, now=now)
            (remote / names[1]).write_bytes(b'changed')
            with self.assertRaises(ValueError): execute(prepared, snapshot, prepared['approvalDigest'], adapter, now=now)
            self.assertTrue((remote / names[0]).exists())
            (remote / names[1]).write_bytes(('fictional ' + names[1]).encode())
            self.assertEqual(execute(prepared, snapshot, prepared['approvalDigest'], adapter, now=now), 2)
            self.assertFalse((remote / names[0]).exists())
            self.assertFalse((base / names[0].removesuffix('.tar.age') / names[0]).exists())
            self.assertTrue((base / names[0].removesuffix('.tar.age') / 'receipt.json').exists())
            self.assertTrue(all((remote / name).exists() for name in names[1:]))


if __name__ == '__main__': unittest.main()
