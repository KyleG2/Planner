"""Check the isolated app smoke-test service and expiry contracts without starting anything."""
import importlib.util
import sys
import types
import unittest
from pathlib import Path

if sys.platform == 'win32':
    sys.modules['fcntl'] = types.ModuleType('fcntl')
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('app_smoke', ROOT / 'deploy/rehearsal/run_app_smoke.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
STAMP = '20261208_013709'
BASE = 'planner-rehearsal-app-expire-' + STAMP + '-abcdef123456'
GUARD = 'planner-rehearsal-guard-' + STAMP + '.service'


class RehearsalAppSmoke(unittest.TestCase):
    def test_expiry_timer_contract_rejects_wrong_units_or_action(self):
        timer, service = BASE + '.timer', BASE + '.service'
        properties = {(timer, 'ActiveState'): 'active', (timer, 'Triggers'): service,
                      (timer, 'TimersMonotonic'): '{ OnActiveUSec=3min ; next_elapse=fixture }',
                      (service, 'Transient'): 'yes', (service, 'DropInPaths'): '',
                      (service, 'FragmentPath'): '/run/systemd/transient/' + service,
                      (service, 'ExecStart'): '{ path=/usr/bin/systemctl ; argv[]=/usr/bin/systemctl start ' + GUARD + ' ; fixture }'}
        module.verify_timer(BASE, GUARD, lambda unit, prop: properties[unit, prop])
        for key, invalid in [((timer, 'ActiveState'), 'inactive'), ((timer, 'Triggers'), 'other.service'),
                             ((timer, 'TimersMonotonic'), '{ OnActiveUSec=2h ; }'),
                             ((service, 'Transient'), 'no'), ((service, 'DropInPaths'), '/tmp/override'),
                             ((service, 'FragmentPath'), '/tmp/unsafe.service'),
                             ((service, 'ExecStart'), '{ path=/bin/true ; argv[]=/bin/true ; }')]:
            changed = dict(properties); changed[key] = invalid
            with self.subTest(key=key), self.assertRaises(ValueError):
                module.verify_timer(BASE, GUARD, lambda unit, prop: changed[unit, prop])

    def test_units_use_separate_names_accounts_and_credential_files(self):
        for part in ('web', 'api', 'proxy'):
            path = Path('/fictional/private-config')
            command = module.service_command(STAMP, part, path, ['/usr/bin/true'])
            user = 'planner-api' if part == 'api' else 'planner-web'
            self.assertIn('--unit=planner-rehearsal-' + part + '-' + STAMP, command)
            self.assertIn('--property=User=' + user, command)
            self.assertIn('--property=Group=' + user, command)
            self.assertIn('--property=LoadCredential=config:' + str(path), command)
            self.assertIn('--property=NoNewPrivileges=yes', command)
            self.assertFalse(any(value in ('--unit=planner-web', '--unit=planner-api') for value in command))
        for stamp, part in (('../planner-web', 'web'), (STAMP, 'planner-web')):
            with self.assertRaises(ValueError):
                module.service_command(stamp, part, Path('/fixture'), ['/usr/bin/true'])


if __name__ == '__main__':
    unittest.main(verbosity=2)
