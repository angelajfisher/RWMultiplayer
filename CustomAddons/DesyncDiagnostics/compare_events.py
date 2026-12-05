#!/usr/bin/env python3
"""Compare current DesyncDiagnostics Events-*.tsv captures from two peers."""
import argparse
import collections
import csv
import json
from pathlib import Path


def read(path):
    path = Path(path)
    # Each dump is a full ring snapshot, not a rotation part. Use the newest.
    files = sorted(path.glob('Events-*.tsv')) if path.is_dir() else [path]
    if not files:
        raise ValueError(f'No Events-*.tsv files in {path}')
    if path.is_dir():
        files = files[-1:]
    rows = collections.defaultdict(list)
    versions = set()
    for file in files:
        with file.open(newline='') as stream:
            metadata = stream.readline()
            if not metadata.startswith('# DesyncDiagnostics '):
                raise ValueError(f'{file}: not a DesyncDiagnostics event capture')
            versions.add(metadata.split()[2])
            # SaveEvents writes raw TSV: quotes have no escaping semantics.
            reader = csv.DictReader(stream, delimiter='\t', quoting=csv.QUOTE_NONE)
            required = {'seq', 'map', 'tick', 'event', 'randBefore', 'randAfter'}
            if not required.issubset(reader.fieldnames or ()):
                raise ValueError(f'{file}: unsupported event columns')
            for row in reader:
                if None in row or None in row.values() or not row['event']:
                    continue  # Incomplete final row from a copied capture.
                key = (int(row['map']), int(row['tick']))
                # Sequence numbers and managed stack paths are local diagnostics;
                # name can be a localized ThingDef label.
                rows[key].append((int(row['seq']), {k: v for k, v in row.items()
                    if k not in ('seq', 'map', 'tick', 'callStack', 'name')}))
    if len(versions) != 1:
        raise ValueError(f'Mixed capture versions in {path}: {sorted(versions)}')
    return versions.pop(), rows


def compare(host, client):
    host_version, host_rows = host
    client_version, client_rows = client
    if host_version != client_version:
        return {'status': 'incompatible', 'versions': [host_version, client_version]}

    def ranges(rows):
        result = {}
        for map_id, tick in rows:
            lo, hi = result.get(map_id, (tick, tick))
            result[map_id] = min(lo, tick), max(hi, tick)
        return result

    host_ranges, client_ranges = ranges(host_rows), ranges(client_rows)
    keys = sorted((key for key in host_rows.keys() | client_rows.keys()
        if key[0] in host_ranges and key[0] in client_ranges
        # Both ring start and dump end can cut an operation in half.
        and max(host_ranges[key[0]][0], client_ranges[key[0]][0]) < key[1]
        < min(host_ranges[key[0]][1], client_ranges[key[0]][1])),
        key=lambda key: (key[1], key[0]))
    if not keys:
        return {'status': 'no_overlap', 'message': 'No shared complete interior ticks in these captures.'}
    for key in keys:
        left = [row for _, row in sorted(host_rows.get(key, []))]
        right = [row for _, row in sorted(client_rows.get(key, []))]
        for index in range(max(len(left), len(right))):
            a = left[index] if index < len(left) else None
            b = right[index] if index < len(right) else None
            if a != b:
                return {'status': 'different', 'map_tick': key, 'index': index,
                    'host': a, 'client': b,
                    'note': 'First recorded difference; it may follow the actual desync cause.'}
    return {'status': 'matching', 'map_ticks': len(keys),
        'message': 'Captured events match in overlapping complete interior ticks.'}


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('host', help='Host Events-*.tsv file or directory')
    parser.add_argument('client', help='Client Events-*.tsv file or directory')
    args = parser.parse_args()
    print(json.dumps(compare(read(args.host), read(args.client)), indent=2))
