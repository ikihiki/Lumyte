#!/usr/bin/env python3
"""Compile main native/Wasm Cargo closures at the CI path and prove warm reuse."""
import argparse
import json
import os
from pathlib import Path
import re
import subprocess

ROOT = Path('/home/runner/work/Lumyte/Lumyte')
OWN = {'lumyte_text_parley', 'lumyte_svg_usvg', 'wgpu-native'}


def run(command, log):
    result = subprocess.run(command, cwd=ROOT, text=True, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log.write_text(result.stdout)
    print(result.stdout, flush=True)
    if result.returncode:
        raise RuntimeError(f'Cargo precompile command failed: {command}; {log}')
    return result.stdout


def build(backend, log, extra=()):
    return run(['dotnet', 'run', '--project', 'build', '-c', 'Release', '--no-build', '--no-restore',
                '--', '--root', str(ROOT), '--target', 'Native', '--native-backend', backend,
                '--python', Path('/opt/lumyte/python-path').read_text().strip(), *extra], log)


def wasm_arguments(log):
    run(['dotnet', 'restore', 'samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj', '--runtime', 'browser-wasm', '-p:LumyteSamplePlatform=Browser', '-p:NuGetAudit=false'], log.with_name('wasm-restore.log'))
    text = run(['dotnet', 'msbuild', 'samples/Lumyte.Documentation.Runner/Lumyte.Documentation.Runner.csproj',
                '-p:LumyteSamplePlatform=Browser', '-target:_SetupEmscripten',
                '-getProperty:EmscriptenSdkToolsPath,EmscriptenCacheSdkCacheDir,EmscriptenNodeToolsPath',
                '-verbosity:quiet'], log)
    properties = None
    for match in re.finditer(r'\{', text):
        try:
            value, _ = json.JSONDecoder().raw_decode(text[match.start():])
            if isinstance(value, dict) and 'Properties' in value:
                properties = value['Properties']
                break
        except ValueError:
            pass
    if properties is None:
        raise ValueError('SDK did not report Emscripten properties')
    sdk = Path(properties['EmscriptenSdkToolsPath'])
    cache = Path(properties['EmscriptenCacheSdkCacheDir'])
    node = Path(properties['EmscriptenNodeToolsPath']) / 'bin/node'
    if not (sdk / 'emscripten/emcc.py').is_file() or not node.is_file() or not cache.is_dir():
        raise ValueError('Incomplete pinned Emscripten SDK')
    return ['--emsdk', str(sdk), '--cache', str(cache), '--node', str(node)]


def assert_dependencies_fresh(text):
    text = re.sub(r'\x1b\[[0-?]*[ -/]*[@-~]', '', text)
    if not re.search(r'\bFinished\b', text):
        raise ValueError('Missing Cargo completion evidence')
    compiled = set(re.findall(r'\bCompiling\s+([\w-]+)\s+v', text))
    unexpected = compiled - OWN
    if unexpected:
        raise ValueError('Dependencies or Rust std rebuilt on warm invocation: ' + ', '.join(sorted(unexpected)))


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('profile', choices=('native', 'browser'))
    parser.add_argument('--warm-only', action='store_true')
    parser.add_argument('--logs', type=Path, required=True)
    args = parser.parse_args()
    if Path.cwd() != ROOT:
        raise ValueError('Use the exact CI workspace path: ' + str(ROOT))
    args.logs.mkdir(parents=True, exist_ok=True)
    backends = ['parley', 'usvg', 'wgpu']
    wasm = wasm_arguments(args.logs / 'emscripten.log') if args.profile == 'browser' else []
    if args.profile == 'browser':
        backends.append('parley-wasm')
    if not args.warm_only:
        for backend in backends:
            build(backend, args.logs / (backend + '-cold.log'), wasm if backend == 'parley-wasm' else [])
    for backend in backends:
        text = build(backend, args.logs / (backend + '-warm.log'), wasm if backend == 'parley-wasm' else [])
        assert_dependencies_fresh(text)
    print('PASS no native/Wasm dependency or Rust standard-library recompilation:', args.profile)


if __name__ == '__main__':
    main()
