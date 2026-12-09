"""Prepare and validate an approved encrypted-archive cleanup, without a live adapter.

This module has no CLI, scheduler, filesystem deletion or cloud deletion implementation.
A future production adapter must verify receipt hashes against remote bytes and perform
targeted deletes; it must be reviewed and enabled separately. The planning and approval
rules can be tested now with synthetic adapters and data.
"""
import datetime as dt
import hashlib
import json
from retention_inventory import NAME, PROTECTED
from retention_plan import review


def _digest(value):
    return hashlib.sha256(json.dumps(value, sort_keys=True, separators=(',', ':')).encode()).hexdigest()


def prepare(inventory):
    """Return exact actions and two remote safety anchors, plus an approval digest."""
    if not isinstance(inventory, dict) or 'locations' not in inventory:
        raise ValueError('Location-aware inventory is required.')
    review_result = review(inventory)
    by_id = {item['id']: item for item in inventory['backups']}
    candidates = []
    for row in review_result['decisions']:
        item = by_id[row['id']]
        if row['localCandidate'] or row['remoteCandidate']:
            if (not NAME.fullmatch(row['id']) or not row['id'].startswith('planner-retained-')
                    or row['id'] in PROTECTED or item['protected'] or not item['verified']):
                raise ValueError('An unverified, protected or legacy archive was selected.')
            if row['localCandidate']:
                if not row['remotePresent']: raise ValueError('A local candidate has no remote copy.')
                candidates.append({'id': row['id'], 'location': 'local'})
            if row['remoteCandidate']: candidates.append({'id': row['id'], 'location': 'remote'})
    # Keep and reverify at least two independent remote copies before any cleanup.
    anchors = [row['id'] for row in review_result['decisions']
               if row['remotePresent'] and row['keepRemote'] and by_id[row['id']]['verified']][:2]
    if candidates and len(anchors) < 2: raise ValueError('At least two retained, verified remote backups are required.')
    if candidates:
        as_of = dt.datetime.fromisoformat(inventory['asOf'].replace('Z', '+00:00'))
        newest = dt.datetime.fromisoformat(by_id[anchors[0]]['createdAt'].replace('Z', '+00:00'))
        if as_of - newest > dt.timedelta(hours=30): raise ValueError('The newest verified backup is too old for cleanup.')
    payload = {'asOf': inventory['asOf'], 'inventoryDigest': _digest(inventory),
               'anchors': anchors, 'actions': sorted(candidates, key=lambda row: (row['id'], row['location']))}
    return {**payload, 'approvalDigest': _digest(payload)}


def execute(prepared, inventory, approved_digest, adapter, *, now=None):
    """Recheck an exact plan then use a trusted adapter; never run without approval.

    Adapter methods verify_remote(name), verify_local(name) and delete(name, location)
    must be fail-closed. The production adapter and its host access are not implemented.
    A failure can leave earlier approved deletions complete; callers must report that.
    """
    if not isinstance(prepared, dict) or not isinstance(approved_digest, str) or prepare(inventory) != prepared:
        raise ValueError('The inventory or cleanup plan changed.')
    if prepared['approvalDigest'] != approved_digest:
        raise ValueError('The exact cleanup plan was not approved.')
    now = now or dt.datetime.now(dt.timezone.utc)
    created = dt.datetime.fromisoformat(prepared['asOf'].replace('Z', '+00:00'))
    if created.tzinfo is None or now.tzinfo is None or not dt.timedelta(0) <= now - created <= dt.timedelta(hours=24):
        raise ValueError('The cleanup plan is stale or has an invalid timezone.')
    for name in prepared['anchors']:
        if not adapter.verify_remote(name): raise ValueError('A retained remote safety backup failed verification.')
    # Validate the entire candidate set before the first deletion.
    for item in prepared['actions']:
        if not adapter.verify_remote(item['id']): raise ValueError('A candidate remote archive failed verification.')
        if item['location'] == 'local' and not adapter.verify_local(item['id']):
            raise ValueError('A candidate local archive failed verification.')
    for item in prepared['actions']:
        # Recheck immediately before each operation to limit time-of-check/time-of-use races.
        if not adapter.verify_remote(item['id']) or (item['location'] == 'local' and not adapter.verify_local(item['id'])):
            raise ValueError('A candidate changed before deletion.')
        adapter.delete(item['id'], item['location'])
    return len(prepared['actions'])
