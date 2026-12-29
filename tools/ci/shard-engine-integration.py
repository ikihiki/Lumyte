#!/usr/bin/env python3
"""Partition the discovered engine integration classes without a maintained test inventory."""
import argparse
import json
from pathlib import Path
import re
import subprocess


def partition(output, count):
    if count < 1:
        raise ValueError('Shard count must be positive')
    classes = {}
    listing = False
    for line in output.splitlines():
        text = line.strip()
        if text == 'The following Tests are available:':
            listing = True
            continue
        if not listing or not text:
            continue
        match = re.match(r'^(Lumyte\.Build\.IntegrationTests\.[A-Za-z0-9_+.]+)\.[A-Za-z0-9_]+(?:\(|$)', text)
        if not match:
            raise ValueError('Unsupported discovered test name: ' + text)
        name = match.group(1)
        classes[name] = classes.get(name, 0) + 1
    if not classes:
        raise ValueError('No integration tests discovered')
    shards = [[] for _ in range(count)]
    sizes = [0] * count
    for name in sorted(classes, key=lambda value: (-classes[value], value)):
        index = min(range(count), key=lambda value: (sizes[value], value))
        shards[index].append(name)
        sizes[index] += classes[name]
    return shards


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--index', type=int, required=True)
    parser.add_argument('--count', type=int, required=True)
    args = parser.parse_args()
    if not 0 <= args.index < args.count:
        parser.error('index must be inside count')
    project = 'modules/build/tests/Lumyte.Build.IntegrationTests'
    subprocess.run(['dotnet', 'build', project, '-c', 'Release', '--nologo'], check=True)
    command = ['dotnet', 'test', project, '-c', 'Release', '--no-build', '--no-restore']
    discovery = subprocess.run(command + ['--list-tests'], text=True, capture_output=True, check=True)
    shards = partition(discovery.stdout, args.count)
    selected = shards[args.index]
    if not selected:
        raise ValueError('Empty integration shard; adjust shard count')
    directory = Path(project) / 'TestResults'
    directory.mkdir(parents=True, exist_ok=True)
    (directory / f'shard-{args.index}.json').write_text(json.dumps({'shards': shards, 'selected': args.index}, indent=2))
    print(f'Running integration shard {args.index + 1}/{args.count}: {len(selected)} classes', flush=True)
    expression = '|'.join('FullyQualifiedName~' + name + '.' for name in selected)
    subprocess.run(command + ['--filter', expression, '--logger', f'trx;LogFileName=integration-{args.index}.trx', '--logger', 'console;verbosity=normal'], check=True)


if __name__ == '__main__':
    main()
