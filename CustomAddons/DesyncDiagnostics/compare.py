#!/usr/bin/env python3
"""Legacy pawn-span TSV comparator; use compare_events.py for current Events-*.tsv."""
import argparse
import collections
import pathlib
import re

class Capture(dict):
    def __init__(self, *args, sparse=False, **kwargs):
        super().__init__(*args, **kwargs)
        self.sparse = sparse

def read(path):
    path = pathlib.Path(path)
    files = list(path.glob('*.tsv')) if path.is_dir() else [path]
    if not files:
        raise ValueError(f'No TSV logs in {path}')
    # A directory may contain many game starts: use its newest session only.
    session = max(p.name.split('-part')[0] for p in files)
    files = [p for p in files if p.name.split('-part')[0] == session]
    def part(p):
        with p.open() as f:
            m = re.search(r'part=(\d+)', f.readline())
        return int(m.group(1)) if m else 0
    groups = collections.defaultdict(list)
    sparse = False
    for file in sorted(files, key=part):
        with file.open() as f:
            for line in f:
                if line.startswith('#'):
                    sparse = sparse or 'sparse=true' in line
                    continue
                if not line.endswith('\n'):
                    continue
                cells = line.rstrip('\n').split('\t')
                if len(cells) < 4:
                    continue
                tick, map_id, pawn, event = cells[:4]
                state = dict(c.split('=', 1) for c in cells[4:] if '=' in c)
                groups[(int(map_id), int(tick), pawn)].append((event, state))
    # Exclude partial first/last ticks and retain only full Pawn.Tick spans.
    return Capture({k: v for k, v in groups.items()
            if any(e == 'Verse.Pawn.Tick/before' for e, _ in v)
            and any(e == 'Verse.Pawn.Tick/after' for e, _ in v)}, sparse=sparse)

def compare(left, right):
    if getattr(left, 'sparse', False) != getattr(right, 'sparse', False):
        return {'status': 'incompatible', 'message': 'Both peers must use the same capture mode/version.'}
    common = sorted(set(left) & set(right))
    if getattr(left, 'sparse', False):
        # Include events present on only one peer, within overlapping retained ranges.
        def ranges(rows):
            result = {}
            for m, t, p in rows:
                lo, hi = result.get((m, p), (t, t))
                result[(m, p)] = (min(lo, t), max(hi, t))
            return result
        a, b = ranges(left), ranges(right)
        common = sorted(k for k in set(left) | set(right)
                        if (k[0], k[2]) in a and (k[0], k[2]) in b
                        and max(a[(k[0], k[2])][0], b[(k[0], k[2])][0]) <= k[1]
                        <= min(a[(k[0], k[2])][1], b[(k[0], k[2])][1]))
    if not common:
        return {'status': 'no_overlap', 'message': 'No complete shared pawn ticks; collect logs from both peers in the same session.'}
    for key in common:
        a, b = left.get(key, []), right.get(key, [])
        if a == b:
            continue
        for index in range(max(len(a), len(b))):
            ea, sa = a[index] if index < len(a) else ('<missing>', {})
            eb, sb = b[index] if index < len(b) else ('<missing>', {})
            if (ea, sa) != (eb, sb):
                return {'status': 'different', 'map_tick_pawn': key, 'event_index': index,
                        'host_event': ea, 'client_event': eb,
                        'fields': {k: {'host': sa.get(k), 'client': sb.get(k)}
                                   for k in sorted(set(sa) | set(sb)) if sa.get(k) != sb.get(k)},
                        'shared_ticks_checked_before': common.index(key)}
    return {'status': 'matching', 'shared_complete_ticks': len(common),
            'message': 'No difference in captured shared ticks; this does not prove the whole simulation is synchronized.'}

if __name__ == '__main__':
    import json
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('host', help='Host TSV file or directory')
    p.add_argument('client', help='Client TSV file or directory')
    args = p.parse_args()
    print(json.dumps(compare(read(args.host), read(args.client)), indent=2))
