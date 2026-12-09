import importlib.util
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location('retention_plan', Path(__file__).resolve().parents[1] / 'deploy/retention_plan.py')
module = importlib.util.module_from_spec(spec)
spec.loader.exec_module(module)


def backup(name, when, verified=True, protected=False):
    return {'id': name, 'createdAt': when, 'verified': verified, 'protected': protected}


class RetentionTests(unittest.TestCase):
    def test_tiers_choose_latest_per_period_and_keep_pins_and_unknowns(self):
        rows = [backup('latest', '2026-12-09T03:00:00Z'), backup('same-day-older', '2026-12-09T01:00:00Z'),
                backup('seven-days-ago', '2026-12-02T03:00:00Z'), backup('old-week', '2026-11-10T03:00:00Z'),
                backup('old-month', '2026-03-01T03:00:00Z'), backup('too-old', '2025-01-01T03:00:00Z'),
                backup('pin', '2025-02-01T03:00:00Z', protected=True), backup('failed', '2025-02-02T03:00:00Z', verified=False)]
        result = {r['id']: r for r in module.plan('2026-12-09T04:00:00Z', rows)}
        self.assertEqual(result['latest']['remoteReasons'], ['daily', 'weekly', 'monthly'])
        self.assertTrue(result['latest']['keepLocal'])
        self.assertTrue(result['same-day-older']['keepRemote'] and result['same-day-older']['keepLocal'])
        self.assertFalse(result['seven-days-ago']['keepLocal'])
        self.assertIn('weekly', result['old-week']['remoteReasons'])
        self.assertEqual(result['old-month']['remoteReasons'], ['monthly'])
        self.assertFalse(result['too-old']['keepRemote'])
        self.assertTrue(result['pin']['keepRemote'] and result['pin']['keepLocal'])
        self.assertTrue(result['failed']['keepRemote'] and result['failed']['keepLocal'])

    def test_bad_evidence_and_duplicate_or_future_records_fail_closed(self):
        now = '2026-12-09T04:00:00Z'
        for rows in ([backup('x','2026-12-10T00:00:00Z')], [backup('x','2026-12-01T00:00:00')],
                     [backup('x','2026-12-01T00:00:00Z'),backup('x','2026-12-02T00:00:00Z')],
                     [backup('x','2026-12-01T00:00:00Z',verified='yes')]):
            with self.subTest(rows=rows), self.assertRaises(ValueError): module.plan(now, rows)

    def test_location_inventory_never_marks_a_missing_copy_for_cleanup(self):
        row = backup('old', '2025-01-01T00:00:00Z')
        inventory = {'asOf':'2026-12-09T00:00:00Z', 'backups':[row], 'locations':{'old':{'local':False,'remote':True}}}
        decision = module.review(inventory)['decisions'][0]
        self.assertFalse(decision['localCandidate'])
        self.assertTrue(decision['remoteCandidate'])
        inventory['locations']['old']['remote'] = 'yes'
        with self.assertRaises(ValueError): module.review(inventory)


if __name__ == '__main__': unittest.main()
