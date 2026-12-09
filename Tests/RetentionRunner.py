import datetime as dt
import sys
import types
import unittest
from pathlib import Path

if sys.platform == 'win32': sys.modules['fcntl'] = types.ModuleType('fcntl')
sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
import retention_runner


class RunnerTests(unittest.TestCase):
    def test_requires_fresh_success_and_matching_verified_record(self):
        now = dt.datetime(2026,12,9,5,tzinfo=dt.timezone.utc)
        record = {'utc':'2026-12-09T04:00:00Z','file':'archive','sha256':'a'*64}
        rows = [{'id':'archive','verified':True}]
        retention_runner._recent_success(rows,record,'success',now)
        for data,status in ((record,'exit-code'),({**record,'utc':'2026-12-07T00:00:00Z'},'success'),
                            ({**record,'sha256':'bad'},'success'),({**record,'file':'unknown'},'success')):
            with self.subTest(data=data,status=status), self.assertRaises(ValueError):
                retention_runner._recent_success(rows,data,status,now)

    def test_plan_filename_cannot_escape_private_directory(self):
        self.assertEqual(retention_runner._plan_path('review-20261209T050000Z-aaaaaaaaaaaa.json').parent,retention_runner.PLANS)
        for name in ('../escape','/etc/passwd','review-20261209T050000Z-aaaaaaaaaaaa.json/other'):
            with self.subTest(name=name), self.assertRaises(ValueError): retention_runner._plan_path(name)


if __name__ == '__main__': unittest.main()
