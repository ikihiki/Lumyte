#!/usr/bin/env python3
"""Populate and prove warm reuse of project-declared tool artifacts at the CI path."""
import argparse
import json
import os
from pathlib import Path
import subprocess

ROOT = Path('/home/runner/work/Lumyte/Lumyte')


def run(command, log):
    result = subprocess.run(command, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log.write_text(result.stdout)
    print(result.stdout, flush=True)
    if result.returncode:
        raise RuntimeError(f'Native artifact command failed: {command}; {log}')
    return result.stdout


def build(project, log, browser=False, prepared=False):
    properties = {'LumyteSamplePlatform': 'Browser'} if browser else {}
    arguments = ['dotnet', 'run', '--project', 'build', '-c', 'Release', '--no-build', '--no-restore',
                 '--', '--root', str(ROOT), '--target', 'Native', '--native-project', str(project),
                 '--native-properties-json', json.dumps(properties)]
    if browser:
        arguments += ['--runtime', 'browser-wasm']
    if prepared:
        arguments += ['--no-build']
    return run(arguments, log)


def normalize_tool_environment():
    """Use identical tool precedence in build stages and fresh runtime shells."""
    paths = ['/opt/lumyte/cargo/bin', *os.environ.get('PATH', '').split(os.pathsep)]
    os.environ['PATH'] = os.pathsep.join(dict.fromkeys(paths))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('profile', choices=('native', 'browser'))
    parser.add_argument('--warm-only', action='store_true')
    parser.add_argument('--logs', type=Path, required=True)
    args = parser.parse_args()
    if Path.cwd() != ROOT:
        raise ValueError('Use the exact CI workspace path: ' + str(ROOT))
    normalize_tool_environment()
    args.logs.mkdir(parents=True, exist_ok=True)
    os.environ['LUMYTE_PYTHON'] = Path('/opt/lumyte/python-path').read_text().strip()
    projects = sorted(set(ROOT.glob('native/**/Native.proj')) | set(ROOT.glob('src/**/Native.proj')))
    if not projects:
        raise ValueError('No project-owned native declaration entrypoints were found')
    selected = [(project, False) for project in projects]
    if args.profile == 'browser':
        # This is the image's concrete Browser consumer, not a native backend registry.
        selected.append((ROOT / 'samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj', True))
    for number, (project, browser) in enumerate(selected):
        if not args.warm_only:
            build(project, args.logs / f'{number}-cold.log', browser)
        text = build(project, args.logs / f'{number}-warm.log', browser, prepared=True)
        if 'Cache hit:' not in text or 'Execute Build:' in text:
            raise ValueError('Warm invocation did not restore declared artifacts without compilation: ' + str(project))
    print('PASS declared tool artifact cache reuse:', args.profile)


if __name__ == '__main__':
    main()
