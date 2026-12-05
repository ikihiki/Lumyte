#!/usr/bin/env python3
"""Create/seed standard Cargo target caches. Cargo still validates every build.
No staged native library is treated as a build bypass. Source changes are allowed;
compiler/SDK/recipe changes reject the seed. Every cache byte is hashed before writes.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import platform
import shutil
import subprocess
import sys

TARGETS = ('artifacts/wgpu-native/target', 'artifacts/text-parley/native/cargo',
           'artifacts/svg-usvg/native/cargo', 'artifacts/text-parley/wasm/cargo')
RECIPES = ('build/Build.Parley.cs', 'build/Build.Usvg.cs', 'build/Build.Wgpu.cs',
           'native/wgpu_native/build.py', 'native/wgpu_native/source-info.json')


class Incompatible(ValueError):
    pass


def sha(path):
    h = hashlib.sha256()
    with path.open('rb') as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b''):
            h.update(chunk)
    return h.hexdigest()


def output(*args):
    return subprocess.check_output(args, text=True, stderr=subprocess.STDOUT).strip()


def identity(root, profile):
    tools = {'native': output('rustc', '+1.99.1', '-vV'), 'cc': output('cc', '--version'),
             'sdk': output('dotnet', '--version'), 'host': [platform.system(), platform.machine(), list(platform.libc_ver())],
             'recipes': {name: sha(root / name) for name in RECIPES},
             'flags': {key: os.environ.get(key, '') for key in
                       ('RUSTFLAGS', 'CARGO_ENCODED_RUSTFLAGS', 'CFLAGS', 'CXXFLAGS', 'CC', 'CXX')}}
    if profile == 'browser':
        tools['wasm'] = output('rustc', '+nightly-2026-10-20', '-vV')
        tools['workload'] = output('dotnet', 'workload', '--version')
    return tools


def safe(root, rel):
    if not isinstance(rel, str) or '\\' in rel or ':' in rel or any(x in ('', '.', '..') for x in rel.split('/')):
        raise ValueError('Unsafe Cargo cache path: ' + repr(rel))
    p = root / rel
    if p.is_symlink() or any(parent.is_symlink() for parent in p.parents):
        raise ValueError('Symlink in Cargo cache: ' + rel)
    return p


def create(root, cache, profile):
    cache.mkdir(parents=True, exist_ok=False)
    entries = {}
    targets = TARGETS[3:] if profile == 'browser' else TARGETS[:3]
    for target in targets:
        if not (root / target).is_dir():
            raise ValueError('Missing precompiled target: ' + target)
        for file in sorted((root / target).rglob('*')):
            if file.is_symlink():
                raise ValueError('Unsupported Cargo target symlink: ' + str(file))
            if file.is_file():
                name = file.relative_to(root).as_posix()
                dest = safe(cache, name)
                dest.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(file, dest)
                entries[name] = {'sha256': sha(dest), 'size': dest.stat().st_size,
                                 'mode': dest.stat().st_mode & 0o777}
    manifest = {'version': 1, 'profile': profile, 'identity': identity(root, profile), 'entries': entries}
    if not entries:
        raise ValueError('Empty Cargo cache')
    (cache / 'manifest.json').write_text(json.dumps(manifest, sort_keys=True) + '\n')
    print('Precompiled Cargo files:', len(entries), flush=True)


def seed(root, cache):
    manifest = json.loads((cache / 'manifest.json').read_text())
    if manifest.get('version') != 1 or manifest.get('profile') not in ('native', 'browser'):
        raise ValueError('Unsupported Cargo prebuild manifest')
    if manifest['identity'] != identity(root, manifest['profile']):
        raise Incompatible('Precompiled Cargo toolchain/SDK/recipe mismatch; a fresh build is required')
    entries = manifest['entries']
    if not isinstance(entries, dict) or not entries:
        raise ValueError('Invalid Cargo prebuild entries')
    targets = TARGETS[3:] if manifest['profile'] == 'browser' else TARGETS[:3]
    # Complete validation (including existing destinations) before any writes.
    for name, entry in entries.items():
        if not any(name.startswith(target + '/') for target in targets):
            raise ValueError('Entry outside Cargo target roots: ' + name)
        source, dest = safe(cache, name), safe(root, name)
        if not source.is_file() or source.stat().st_size != entry['size'] or sha(source) != entry['sha256'] or source.stat().st_mode & 0o777 != entry['mode']:
            raise ValueError('Changed precompiled Cargo file: ' + name)
        if dest.exists() and (not dest.is_file() or sha(dest) != entry['sha256'] or dest.stat().st_mode & 0o777 != entry['mode']):
            raise ValueError('Refusing to overwrite existing Cargo output: ' + name)
    for name in entries:
        source, dest = safe(cache, name), safe(root, name)
        if not dest.exists():
            dest.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, dest)
    print('Verified precompiled Cargo files reused:', len(entries), flush=True)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('create', 'seed'))
    parser.add_argument('cache', type=Path)
    parser.add_argument('--root', type=Path, default=Path.cwd())
    parser.add_argument('--profile', choices=('native', 'browser'), default='native')
    args = parser.parse_args()
    if args.action == 'create':
        create(args.root.absolute(), args.cache.absolute(), args.profile)
    else:
        seed(args.root.absolute(), args.cache.absolute())


if __name__ == '__main__':
    try:
        main()
    except Incompatible as error:
        print(str(error), file=sys.stderr)
        sys.exit(3)
