"""Calculate a reviewable Planner backup-retention plan; never delete or modify backups.

Input is a JSON object with an `asOf` UTC timestamp and `backups` array. Each backup
has an opaque `id`, a UTC `createdAt`, and boolean `verified` and `protected` fields.
Only backups independently verified for the relevant destination may be marked verified.
Incomplete/unverified backups are retained for investigation, not deletion candidates.
"""
import argparse
import datetime as dt
import json
import re


def _timestamp(value):
    if not isinstance(value, str):
        raise ValueError('Expected an ISO-8601 timestamp.')
    parsed = dt.datetime.fromisoformat(value.replace('Z', '+00:00'))
    if parsed.tzinfo is None or parsed.utcoffset() is None:
        raise ValueError('Timestamps must include a timezone.')
    return parsed.astimezone(dt.timezone.utc)


def _month_number(day):
    return day.year * 12 + day.month - 1


def plan(as_of, backups):
    """Classify records without filesystem or cloud access, using UTC calendar periods."""
    now = _timestamp(as_of)
    if not isinstance(backups, list):
        raise ValueError('backups must be a list.')
    rows, seen = [], set()
    for item in backups:
        if not isinstance(item, dict) or set(item) != {'id', 'createdAt', 'verified', 'protected'}:
            raise ValueError('Each backup needs exactly id, createdAt, verified and protected.')
        name = item['id']
        if not isinstance(name, str) or not re.fullmatch(r'[A-Za-z0-9._-]{1,200}', name) or name in seen:
            raise ValueError('Backup IDs must be unique simple names.')
        if type(item['verified']) is not bool or type(item['protected']) is not bool:
            raise ValueError('verified and protected must be booleans.')
        created = _timestamp(item['createdAt'])
        if created > now:
            raise ValueError('Future-dated backups require investigation.')
        seen.add(name)
        rows.append((created, name, item))
    rows.sort(key=lambda x: (x[0], x[1]), reverse=True)
    # Last 30 UTC calendar days; one newest verified archive per day. Weekly and
    # monthly selections use ISO weeks/months and can overlap the daily selection.
    daily, weekly, monthly, local = set(), set(), set(), set()
    day_seen, week_seen, month_seen = set(), set(), set()
    current_monday = now.date() - dt.timedelta(days=now.weekday())
    for created, name, item in rows:
        if not item['verified']:
            continue
        day = created.date()
        age_days = (now.date() - day).days
        week = day - dt.timedelta(days=day.weekday())
        week_age = (current_monday - week).days // 7
        month = _month_number(day)
        month_age = _month_number(now.date()) - month
        if age_days < 30 and day not in day_seen:
            daily.add(name); day_seen.add(day)
        if week_age < 8 and week not in week_seen:
            weekly.add(name); week_seen.add(week)
        if month_age < 12 and month not in month_seen:
            monthly.add(name); month_seen.add(month)
        if age_days < 7 and day not in {date for date, _ in local}:
            local.add((day, name))
    local_ids = {name for _, name in local}
    result = []
    for created, name, item in rows:
        reasons = [label for label, ids in [('daily', daily), ('weekly', weekly), ('monthly', monthly)] if name in ids]
        if item['protected']: reasons.append('protected')
        if not item['verified']: reasons.append('unverified: investigate')
        result.append({'id': name, 'keepRemote': bool(reasons), 'remoteReasons': reasons,
                       'keepLocal': name in local_ids or item['protected'] or not item['verified'],
                       'localReasons': (['daily'] if name in local_ids else []) + (['protected'] if item['protected'] else []) + (['unverified: investigate'] if not item['verified'] else [])})
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('inventory', help='Path to a reviewed JSON inventory; no deletion occurs')
    args = parser.parse_args()
    with open(args.inventory, encoding='utf-8') as source:
        inventory = json.load(source)
    if not isinstance(inventory, dict) or set(inventory) != {'asOf', 'backups'}:
        raise ValueError('Inventory must contain exactly asOf and backups.')
    print(json.dumps({'dryRun': True, 'decisions': plan(inventory['asOf'], inventory['backups'])}, indent=2))


if __name__ == '__main__':
    main()
