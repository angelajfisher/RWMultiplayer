#!/usr/bin/env python3
"""Compare v0.7 event captures by map/tick, preserving order within each tick."""
import collections
import json
import pathlib
import re
import argparse

def read(path):
    path = pathlib.Path(path)
    files = list(path.glob('*.events.tsv')) if path.is_dir() else [path]
    if not files:
        raise ValueError('No wedding event captures; collect v0.7.0 logs from both peers.')
    session = max(p.name.split('-part')[0] for p in files)
    files = [p for p in files if p.name.split('-part')[0] == session]
    def part(p):
        with p.open() as f:
            m = re.search(r'part=(\d+)', f.readline())
        if not m: raise ValueError('Missing rotation part header')
        return int(m[1])
    rows = collections.defaultdict(list)
    for p in sorted(files, key=part):
        with p.open() as f:
            for line in f:
                if line.startswith('#') or not line.endswith('\n'): continue
                cells = line.rstrip('\n').split('\t')
                if len(cells) < 4: continue
                state = dict(x.split('=', 1) for x in cells[4:] if '=' in x)
                # Correlation IDs are local to a session, not game state.
                for key in ('event', 'search'): state.pop(key, None)
                rows[(int(cells[1]), int(cells[0]))].append((cells[2], cells[3], state))
    return rows

def compare(a, b):
    def ranges(rows):
        out = {}
        for m, t in rows:
            lo, hi = out.get(m, (t, t)); out[m] = min(lo, t), max(hi, t)
        return out
    ar, br = ranges(a), ranges(b)
    keys = sorted((k for k in a.keys() | b.keys() if k[0] in ar and k[0] in br
        and max(ar[k[0]][0], br[k[0]][0]) <= k[1] <= min(ar[k[0]][1], br[k[0]][1])), key=lambda k: (k[1], k[0]))
    if not keys: return {'status': 'no_overlap'}
    for key in keys:
        left, right = a.get(key, []), b.get(key, [])
        if left != right:
            for i in range(max(len(left), len(right))):
                x = left[i] if i < len(left) else None
                y = right[i] if i < len(right) else None
                if x != y: return {'status': 'different', 'map_tick': key, 'index': i, 'host': x, 'client': y,
                    'note': 'First recorded difference, not necessarily the desync cause. Rotation/copy boundaries may contain partial operations.'}
    return {'status': 'matching', 'map_ticks': len(keys), 'note': 'Only overlapping recorded events were compared.'}

if __name__ == '__main__':
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('host'); p.add_argument('client'); args = p.parse_args()
    print(json.dumps(compare(read(args.host), read(args.client)), indent=2))
