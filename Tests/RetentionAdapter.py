import hashlib
import json
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
import retention_adapter


class AdapterTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        root = Path(self.temp.name)
        self.base = root / 'backups'; self.base.mkdir(mode=0o700)
        self.remote = root / 'remote'; self.remote.mkdir()
        self.config = root / 'config'; self.config.write_text(str(self.remote)); self.config.chmod(0o600)
        self.fake = root / 'fake_rclone.py'
        self.fake.write_text('''import pathlib,sys\nargs=sys.argv[1:]\nroot=pathlib.Path(args[args.index("--config")+1]).read_text()\ntarget=pathlib.Path(root)/args[args.index("--")+1].rsplit("/",1)[-1]\nif args[0]=="cat": sys.stdout.buffer.write(target.read_bytes())\nelif args[0]=="deletefile": target.unlink()\nelse: sys.exit(3)\n''')
        self.name = 'planner-retained-20240101T030000Z-aaaaaaaaaaaa.tar.age'
        self.directory = self.base / self.name.removesuffix('.tar.age'); self.directory.mkdir(mode=0o700)
        self.local = self.directory / self.name; self.local.write_bytes(b'fictional encrypted backup'); self.local.chmod(0o600)
        self.remote_file = self.remote / self.name; self.remote_file.write_bytes(self.local.read_bytes())
        receipt = self.directory / 'receipt.json'
        receipt.write_text(json.dumps({'archive':self.name,'archiveSha256':hashlib.sha256(self.local.read_bytes()).hexdigest(),
                                       'databaseSha256':'b'*64,'schema':'c'*64})); receipt.chmod(0o600)
        self.adapter = retention_adapter.ArchiveAdapter(self.base,self.config,'personal:PlannerBackups',command=(sys.executable,str(self.fake)),timeout=10)

    def test_local_deletion_requires_matching_remote_and_keeps_receipt(self):
        self.assertTrue(self.adapter.verify_local(self.name)); self.assertTrue(self.adapter.verify_remote(self.name))
        self.remote_file.write_bytes(b'changed')
        with self.assertRaises(ValueError): self.adapter.delete(self.name,'local')
        self.assertTrue(self.local.exists())
        self.remote_file.write_bytes(self.local.read_bytes())
        self.adapter.delete(self.name,'local')
        self.assertFalse(self.local.exists()); self.assertTrue(self.remote_file.exists())
        self.assertTrue((self.directory/'receipt.json').exists())

    def test_remote_deletion_requires_matching_bytes_and_never_accepts_pinned_or_legacy_names(self):
        self.remote_file.write_bytes(b'changed')
        with self.assertRaises(ValueError): self.adapter.delete(self.name,'remote')
        self.assertTrue(self.remote_file.exists())
        self.remote_file.write_bytes(self.local.read_bytes())
        self.adapter.delete(self.name,'remote')
        self.assertFalse(self.remote_file.exists()); self.assertTrue(self.local.exists())
        with self.assertRaises(ValueError): self.adapter.delete('../unsafe','remote')
        with self.assertRaises(ValueError): self.adapter.delete(next(iter(retention_adapter.PROTECTED)),'remote')


if __name__ == '__main__': unittest.main()
