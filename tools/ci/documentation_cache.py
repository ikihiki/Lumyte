"""Content key and staging for PR-only reuse of the published Browser host and posters."""
import hashlib
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys

HOST = Path('artifacts/documentation-browser/wwwroot')
POSTERS = Path('artifacts/documentation-posters')
SITE = Path('artifacts/documentation-site')
METADATA = ('controls.json', 'previews.json')


def examples(text):
    """Keep compiler markers, all fences and their source positions, not ordinary prose."""
    lines = []
    fence = None
    pending = False
    # Mirror DocumentationGenerator and ControlsGenerator. If a fence is
    # ambiguous, fall back to the entire file rather than risk a false hit.
    if re.search(r'[\r\x85\u2028\u2029]', text):
        return text
    for index, line in enumerate(text.split('\n')):
        if fence:
            lines.append((index, line))
            closing = line.rstrip()
            if len(closing) >= len(fence) and closing == fence[0] * len(closing):
                fence = None
            continue
        opening = re.fullmatch(r'(`{3,}|~{3,})([^`]*)', line)
        if opening:
            fence = opening[1]
            pending = False
        elif line.startswith(('```', '~~~')):
            return text
        elif 'lumyte:' in line:
            pending = True
        if fence or pending or line == '## Playground':
            lines.append((index, line))
    return text if fence or pending else lines


def cache_key(image):
    if not re.fullmatch(r'[^@\s]+@sha256:[a-f0-9]{64}', image):
        raise ValueError('An immutable Browser toolchain is required.')
    digest = hashlib.sha256(image.encode())
    # CI checks out a clean, exact SHA. Include names, executable bits and blob
    # IDs, even for toolchain/build files that are not themselves .NET sources.
    files = subprocess.check_output(['git', 'ls-files', '--stage', '-z'])
    for entry in files.split(b'\0'):
        if not entry:
            continue
        meta, raw_name = entry.split(b'\t', 1)
        name = raw_name.decode()
        if name.endswith('.md') and name.startswith('docs/'):
            if Path(name).is_symlink():
                raise ValueError('Documentation cache inputs must not be links')
            content = examples(Path(name).read_bytes().decode('utf-8-sig'))
            if not content:
                continue
            meta = json.dumps(content, ensure_ascii=False).encode()
        elif name.startswith(('tests/', 'benchmarks/')) or name == 'README.md':
            continue
        digest.update(b'\0' + raw_name + b'\0' + meta)
    return 'docs-runtime-v1-' + digest.hexdigest()


def poster_paths():
    return {p.relative_to(SITE) for p in (SITE / 'guides').rglob('*.json') if p.name in METADATA}


def manifest():
    if not any((HOST / '_framework').glob('dotnet.native.*.wasm')):
        raise ValueError('Missing Wasm runtime')
    result = {}
    for root in (HOST, POSTERS):
        for path in sorted(root.rglob('*')):
            if path.is_symlink():
                raise ValueError('Unexpected link in documentation cache')
            if path.is_file() and path != POSTERS / 'manifest.json':
                result[str(path)] = hashlib.sha256(path.read_bytes()).hexdigest()
    return result


def stage():
    if POSTERS.exists():
        shutil.rmtree(POSTERS)
    for name in poster_paths():
        target = POSTERS / name
        target.parent.mkdir(parents=True, exist_ok=True)
        shutil.copyfile(SITE / name, target)
    (POSTERS / 'manifest.json').write_text(json.dumps(manifest()))


def valid():
    try:
        return manifest() == json.loads((POSTERS / 'manifest.json').read_text())
    except (ValueError, OSError):
        return False


def apply():
    # Only overwrite expected empty per-guide files, never HTML, headers, etc.
    paths = poster_paths()
    if not paths or paths != {p.relative_to(POSTERS) for p in (POSTERS / 'guides').rglob('*.json')}:
        raise ValueError('Preview layout changed; refusing stale posters')
    for name in paths:
        if (SITE / name).read_bytes() != b'{}':
            raise ValueError(f'Not an empty placeholder: {name}')
        shutil.copyfile(POSTERS / name, SITE / name)


if __name__ == '__main__':
    command = sys.argv[1]
    if command == 'key':
        print('key=' + cache_key(os.environ['LUMYTE_CI_IMAGE']))
    elif command == 'check':
        print('reuse=' + str(valid()).lower())
    elif command == 'stage':
        stage()
    elif command == 'apply':
        apply()
    else:
        raise ValueError(command)
