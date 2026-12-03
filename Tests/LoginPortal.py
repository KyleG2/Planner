"""Read-only proposal checks: persistent accounts and demo data must stay separate."""
import copy
import importlib.util
import json
import os
import stat
import tempfile
import unittest
from pathlib import Path
from unittest.mock import patch

source = Path(__file__).resolve().parents[1] / 'deploy/demo/prepare_login_portal.py'
spec = importlib.util.spec_from_file_location('login_portal', source)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def configuration(database, enabled, host, keys):
    return {'AllowedHosts':host + ';localhost',
            'ConnectionStrings':{'PlannerDb':'Server=tcp:localhost,1433;Database=' + database + ';User ID=app;Password=example;Encrypt=True;TrustServerCertificate=False'},
            'PlannerDemo':{'Enabled':enabled, 'IdleMinutes':30, 'LifetimeMinutes':120},
            'PlannerIdentity':{'KeyRingPath':keys}, 'PlannerApi':{'BaseUrl':'https://localhost:7443'}}


class LoginPortal(unittest.TestCase):
    def setUp(self):
        self.normal = configuration('PlannerDb', False, 'private.tailnet.example', '/var/lib/planner/keys')
        self.web = configuration('Planner_Demo', True, 'kylesplanner.co.uk', '/var/lib/planner-demo/keys')
        self.api = configuration('Planner_Demo', True, 'localhost', '/var/lib/planner-demo/keys')

    def propose(self):
        return module.proposals(self.normal, self.web, self.api, 'kylesplanner.co.uk', 'demo.kylesplanner.co.uk')

    def test_proposals_preserve_connections_keys_and_originals(self):
        originals = copy.deepcopy([self.normal, self.web, self.api])
        proposed = self.propose()
        for name, original in zip(['normal-web.private.json', 'demo-web.private.json', 'demo-api.private.json'], originals):
            for section in ['ConnectionStrings', 'PlannerIdentity', 'PlannerApi']:
                self.assertEqual(proposed[name][section], original[section])
        self.assertEqual([self.normal, self.web, self.api], originals)
        normal = proposed['normal-web.private.json']
        self.assertFalse(normal['PlannerDemo']['Enabled'])
        self.assertEqual(normal['PlannerDemo']['EntryUrl'], 'https://demo.kylesplanner.co.uk/Demo')
        self.assertIn('private.tailnet.example', normal['AllowedHosts'])
        self.assertIn('demo.kylesplanner.co.uk', proposed['demo-web.private.json']['AllowedHosts'])
        self.assertEqual(proposed['demo-web.private.json']['PlannerDemo']['SignInUrl'], 'https://kylesplanner.co.uk/Account/Login')

    def test_bad_hosts_and_alias_collisions_are_rejected(self):
        for domain, demo in [('https://kylesplanner.co.uk','demo.kylesplanner.co.uk'),
                             ('kylesplanner.co.uk','kylesplanner.co.uk'),
                             ('kylesplanner.co.uk','www.kylesplanner.co.uk'),
                             ('www.demo.kylesplanner.co.uk','demo.kylesplanner.co.uk')]:
            with self.assertRaises(ValueError):
                module.proposals(self.normal, self.web, self.api, domain, demo)

    def test_mixed_databases_and_authentication_modes_are_rejected(self):
        for target, changes in [('normal', {'PlannerDemo':{'Enabled':True}}),
                                ('web', {'PlannerDemo':{'Enabled':False}}),
                                ('api', {'ConnectionStrings':{'PlannerDb':self.normal['ConnectionStrings']['PlannerDb']}})]:
            with self.subTest(target=target):
                originals = copy.deepcopy([self.normal, self.web, self.api])
                getattr(self, target).update(changes)
                with self.assertRaises(ValueError):
                    self.propose()
                self.normal, self.web, self.api = originals

    def test_wildcard_hosts_are_rejected(self):
        self.normal['AllowedHosts'] = '*'
        with self.assertRaises(ValueError):
            self.propose()

    def test_staging_leaves_live_files_unchanged_and_refuses_overwrite(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            normal, demo, preview = root / 'normal.json', root / 'demo', root / 'preview'
            demo.mkdir()
            files = {normal:self.normal, demo / 'web.private.json':self.web, demo / 'api.private.json':self.api}
            for path, value in files.items():
                path.write_text(json.dumps(value))
            before = {path:path.read_bytes() for path in files}
            previous = os.umask(0o077)
            try:
                with patch.object(module, 'NORMAL', normal), patch.object(module, 'DEMO', demo), patch.object(module, 'PREVIEW', preview), \
                     patch.object(module.platform, 'system', return_value='Linux'), patch.object(module.os, 'geteuid', return_value=0, create=True), \
                     patch.object(module, 'read_private', side_effect=lambda path:json.loads(path.read_text())), \
                     patch('sys.argv', ['prepare_login_portal.py']), patch('builtins.print'):
                    module.main()
                    self.assertEqual(len(list(preview.glob('*.private.json'))), 3)
                    self.assertEqual({path:path.read_bytes() for path in files}, before)
                    if os.name == 'posix':
                        self.assertEqual(stat.S_IMODE(preview.stat().st_mode), 0o700)
                        for path in preview.iterdir():
                            self.assertEqual(stat.S_IMODE(path.stat().st_mode), 0o600)
                    with self.assertRaises(ValueError):
                        module.main()
            finally:
                os.umask(previous)


if __name__ == '__main__':
    unittest.main(verbosity=2)
