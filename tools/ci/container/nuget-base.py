#!/usr/bin/env python3
"""Record safe NuGet file identities for optional hash-verified delta transport."""
import argparse
import json
from pathlib import Path
import sys
sys.path.insert(0, str(Path(__file__).resolve().parents[1]))
import prebuilt as p

parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('root', type=Path)
parser.add_argument('output', type=Path)
args = parser.parse_args()
p.no_link_parents(args.root.absolute())
entries = {}
for path in sorted(args.root.rglob('*')):
    if path.is_file() and not path.is_symlink():
        name = 'nuget/' + path.relative_to(args.root).as_posix()
        p.require(p.allowed(name), 'invalid NuGet file: ' + name)
        p.no_link_parents(path.parent)
        entries[name] = p.describe(path, name)
p.require(entries, 'empty NuGet base')
args.output.write_bytes(p.canonical(entries))
print(f'NuGet base: {len(entries)} files')
