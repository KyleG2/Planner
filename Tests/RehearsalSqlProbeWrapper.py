"""Exercise the expiry timer contract without starting services or using a database."""
import importlib.util
import sys
import types
from pathlib import Path

if sys.platform == 'win32':
    sys.modules['fcntl'] = types.ModuleType('fcntl')

path = Path(__file__).resolve().parents[1] / 'deploy/rehearsal/run_sql_probe.py'
spec = importlib.util.spec_from_file_location('sql_probe_wrapper', path)
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)

base = 'planner-rehearsal-probe-expire-20261208_013709'
guard = 'planner-rehearsal-guard-20261208_013709.service'
timer, service = base + '.timer', base + '.service'
properties = {
    (timer, 'ActiveState'): 'active',
    (timer, 'Triggers'): service,
    (timer, 'TimersMonotonic'): '{ OnActiveUSec=2min ; next_elapse=example }',
    (service, 'Transient'): 'yes',
    (service, 'FragmentPath'): '/run/systemd/transient/' + service,
    (service, 'DropInPaths'): '',
    (service, 'ExecStart'): '{ path=/usr/bin/systemctl ; argv[]=/usr/bin/systemctl start ' + guard + ' ; ignore_errors=no }',
}
module.verify_timer(base, guard, lambda unit, prop: properties[unit, prop])
for key, invalid in [
    ((timer, 'ActiveState'), 'inactive'),
    ((timer, 'Triggers'), 'other.service'),
    ((timer, 'TimersMonotonic'), '{ OnActiveUSec=1h ; }'),
    ((service, 'Transient'), 'no'),
    ((service, 'FragmentPath'), '/etc/systemd/system/other.service'),
    ((service, 'DropInPaths'), '/tmp/unexpected.conf'),
    ((service, 'ExecStart'), '{ path=/usr/bin/true ; argv[]=/usr/bin/true ; }'),
]:
    changed = dict(properties)
    changed[key] = invalid
    try:
        module.verify_timer(base, guard, lambda unit, prop: changed[unit, prop])
    except ValueError:
        continue
    raise AssertionError('An invalid timer property was accepted: ' + str(key))
print('SQL probe expiry timer contract passed.')
