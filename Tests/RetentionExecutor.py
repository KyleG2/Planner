import datetime as dt
import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1] / 'deploy'))
import retention_executor as cleanup


def item(stamp, suffix, verified=True, protected=False):
    return {'id':f'planner-retained-{stamp}Z-{suffix}.tar.age',
            'createdAt':dt.datetime.strptime(stamp,'%Y%m%dT%H%M%S').replace(tzinfo=dt.timezone.utc).isoformat(),
            'verified':verified,'protected':protected}


class Adapter:
    def __init__(self): self.deleted=[];self.invalid=set()
    def verify_remote(self,name): return (name,'remote') not in self.invalid
    def verify_local(self,name): return (name,'local') not in self.invalid
    def delete(self,name,location): self.deleted.append((name,location))


class ExecutorTests(unittest.TestCase):
    def setUp(self):
        self.old=item('20250101T030000','a'*12)
        self.recent=item('20261209T030000','b'*12)
        self.second=item('20261208T030000','c'*12)
        self.unknown=item('20250102T030000','d'*12,verified=False)
        self.pinned=item('20250103T030000','e'*12,protected=True)
        rows=[self.old,self.recent,self.second,self.unknown,self.pinned]
        self.inventory={'asOf':'2026-12-09T04:00:00+00:00','backups':rows,
                        'locations':{row['id']:{'local':True,'remote':True} for row in rows}}
        self.now=dt.datetime(2026,12,9,5,tzinfo=dt.timezone.utc)

    def test_exact_plan_contains_only_verified_expired_nonprotected_copies(self):
        plan=cleanup.prepare(self.inventory)
        self.assertEqual(plan['actions'],[{'id':self.old['id'],'location':'local'},{'id':self.old['id'],'location':'remote'}])
        self.assertEqual(plan['anchors'],[self.recent['id'],self.second['id']])
        adapter=Adapter()
        self.assertEqual(cleanup.execute(plan,self.inventory,plan['approvalDigest'],adapter,now=self.now),2)
        self.assertEqual(len(adapter.deleted),2)

    def test_no_deletion_if_approval_inventory_or_safety_verification_changes(self):
        plan=cleanup.prepare(self.inventory);adapter=Adapter()
        with self.assertRaises(ValueError): cleanup.execute(plan,self.inventory,'wrong',adapter,now=self.now)
        changed={**self.inventory,'asOf':'2026-12-09T04:01:00+00:00'}
        with self.assertRaises(ValueError): cleanup.execute(plan,changed,plan['approvalDigest'],adapter,now=self.now)
        adapter.invalid.add((self.second['id'],'remote'))
        with self.assertRaises(ValueError): cleanup.execute(plan,self.inventory,plan['approvalDigest'],adapter,now=self.now)
        self.assertEqual(adapter.deleted,[])

    def test_stale_plan_and_too_few_remote_anchors_are_rejected(self):
        plan=cleanup.prepare(self.inventory)
        with self.assertRaises(ValueError): cleanup.execute(plan,self.inventory,plan['approvalDigest'],Adapter(),now=self.now+dt.timedelta(days=2))
        self.inventory['locations'][self.second['id']]['remote']=False
        self.second['verified']=False
        self.pinned['verified']=False
        with self.assertRaises(ValueError): cleanup.prepare(self.inventory)

    def test_cleanup_requires_a_recent_verified_backup(self):
        self.inventory['asOf']='2027-01-15T04:00:00+00:00'
        with self.assertRaisesRegex(ValueError, 'too old'): cleanup.prepare(self.inventory)


if __name__ == '__main__': unittest.main()
