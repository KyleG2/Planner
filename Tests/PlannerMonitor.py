import datetime as dt
import importlib.util
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
spec = importlib.util.spec_from_file_location('planner_monitor', Path(__file__).resolve().parents[1] / 'deploy/planner_monitor.py')
monitor = importlib.util.module_from_spec(spec)
spec.loader.exec_module(monitor)
NOW = dt.datetime(2026, 12, 9, 4, tzinfo=dt.timezone.utc)
RECORD = {'utc': '2026-12-09T03:00:00Z', 'file': 'planner-retained-example.tar.age', 'sha256': 'a' * 64}


class MonitorTests(unittest.TestCase):
    def test_space_thresholds(self):
        self.assertEqual(monitor.evaluate({'disk': (100, 21)}, RECORD, NOW)['status'], 'ok')
        self.assertEqual(monitor.evaluate({'disk': (100, 20)}, RECORD, NOW)['status'], 'warning')
        self.assertEqual(monitor.evaluate({'disk': (100, 10)}, RECORD, NOW)['status'], 'critical')

    def test_stale_and_invalid_backup_records_are_critical(self):
        stale = {**RECORD, 'utc': '2026-12-07T21:59:00Z'}
        self.assertEqual(monitor.evaluate({'disk': (100, 80)}, stale, NOW)['status'], 'critical')
        self.assertEqual(monitor.evaluate({'disk': (100, 80)}, None, NOW)['status'], 'critical')
        self.assertEqual(monitor.evaluate({'disk': (100, 80)}, {**RECORD, 'sha256': 'wrong'}, NOW)['status'], 'critical')
        self.assertEqual(monitor.evaluate({'disk': (100, 80)}, {**RECORD, 'utc': '2026-12-10T00:00:00Z'}, NOW)['status'], 'critical')

    def test_failed_or_unavailable_service_status_is_immediately_critical(self):
        for status in ('exit-code', 'timeout', 'unavailable', ''):
            with self.subTest(status=status):
                result = monitor.evaluate({'disk': (100, 80)}, RECORD, NOW, status)
                self.assertEqual(result['status'], 'critical')
                self.assertEqual(result['alerts'][0]['code'], 'backup-service-failed')

    def test_invalid_space_values_fail_closed(self):
        with self.assertRaises(ValueError): monitor.evaluate({'disk': (0, 0)}, RECORD, NOW)


if __name__ == '__main__': unittest.main()
