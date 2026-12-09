"""Validate the bounded browser rehearsal timer and distinct service units."""
import importlib.util
import sys
import types
import unittest
from pathlib import Path
from types import SimpleNamespace

if sys.platform == 'win32':
    sys.modules['fcntl'] = types.ModuleType('fcntl')
ROOT = Path(__file__).resolve().parents[1]
spec = importlib.util.spec_from_file_location('browser_rehearsal', ROOT / 'deploy/rehearsal/start_browser_rehearsal.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)
STAMP = '20261208_013709'
BASE = 'planner-rehearsal-app-expire-' + STAMP + '-abcdef123456'
GUARD = 'planner-rehearsal-guard-' + STAMP + '.service'


class BrowserRehearsal(unittest.TestCase):
    def test_timer_enforces_fifteen_minutes_and_expected_guard(self):
        timer, service = BASE + '.timer', BASE + '.service'
        properties = {(timer, 'ActiveState'): 'active', (timer, 'Triggers'): service,
                      (timer, 'TimersMonotonic'): '{ OnActiveUSec=15min ; next_elapse=fixture }',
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

    def test_only_rehearsal_unit_names_are_accepted(self):
        for part in ('web', 'api', 'proxy'):
            path = Path('/fictional/config')
            command = module.service_command(STAMP, part, path, ['/usr/bin/true'])
            self.assertIn('--unit=planner-rehearsal-' + part + '-' + STAMP, command)
            self.assertIn('--property=LoadCredential=config:' + str(path), command)
            self.assertIn('--property=NoNewPrivileges=yes', command)
        for stamp, part in (('../planner-web', 'web'), (STAMP, 'planner-web')):
            with self.assertRaises(ValueError):
                module.service_command(stamp, part, Path('/fixture'), ['/usr/bin/true'])

    def test_rejects_prior_active_timer(self):
        def runner(result):
            return lambda *args, **kwargs: result
        module.ensure_no_prior_timers(STAMP, runner(SimpleNamespace(returncode=0, stdout='')))
        for result in (SimpleNamespace(returncode=0, stdout='older.timer loaded active'),
                       SimpleNamespace(returncode=1, stdout='')):
            with self.assertRaises(ValueError):
                module.ensure_no_prior_timers(STAMP, runner(result))

    def test_key_metadata_rejects_links_or_other_owners(self):
        args = ['key-01234567-abcd.xml', False, True, 10, 20, 0o640, {10, 11}, 20]
        module.validate_retained_key(*args)
        for index, value in ((0, '../key.xml'), (1, True), (2, False), (3, 99),
                             (4, 99), (5, 0o660), (5, 0o644)):
            changed = list(args); changed[index] = value
            with self.subTest(index=index, value=value), self.assertRaises(ValueError):
                module.validate_retained_key(*changed)


if __name__ == '__main__':
    unittest.main(verbosity=2)
