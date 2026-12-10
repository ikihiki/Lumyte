"""Compile explicitly marked, top-level C# fences as one ordinary .NET program."""

import argparse
import hashlib
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]
MARKER = '<!-- lumyte:run -->'
EXAMPLE = re.compile(r'<!-- lumyte:example id=([a-z][a-z0-9-]*) -->')
OPEN = re.compile(r'(`{3,}|~{3,})([^`\n]*)$')


def extract_examples(text: str, source: str) -> dict[str, str]:
    """Support top-level fences only; never interpret markers inside code fences."""
    lines = text.splitlines()
    examples = {}
    current = 'default'
    pending = False
    index = 0
    while index < len(lines):
        line = lines[index]
        example = EXAMPLE.fullmatch(line)
        if example:
            if pending:
                raise ValueError(f'{source}:{index + 1}: duplicate run marker')
            current = example.group(1)
            if current in examples:
                raise ValueError(f'{source}:{index + 1}: duplicate example id {current}')
            examples[current] = []
            pending = True
            index += 1
            continue
        if line == MARKER:
            if pending:
                raise ValueError(f'{source}:{index + 1}: duplicate run marker')
            pending = True
            index += 1
            continue
        opening = OPEN.fullmatch(line)
        if opening:
            fence, language = opening.groups()
            first = index + 2
            closing = re.compile(re.escape(fence[0]) + '{' + str(len(fence)) + r',}\s*')
            index += 1
            code = []
            while index < len(lines) and not closing.fullmatch(lines[index]):
                code.append(lines[index])
                index += 1
            if index == len(lines):
                raise ValueError(f'{source}:{first - 1}: unclosed code fence')
            if pending:
                if language.strip() != 'csharp' or not any(s.strip() for s in code):
                    raise ValueError(f'{source}:{first}: run marker requires nonempty csharp fence')
                escaped = source.replace('\\', '\\\\').replace('"', '\\"')
                examples.setdefault(current, []).append(f'#line {first} "{escaped}"\n' + '\n'.join(code) + '\n#line default\n')
                pending = False
        elif pending and line.strip():
            raise ValueError(f'{source}:{index + 1}: run marker must precede a top-level fence')
        elif line.lstrip().startswith('<!-- lumyte:'):
            raise ValueError(f'{source}:{index + 1}: unknown or indented run marker')
        index += 1
    if pending:
        raise ValueError(f'{source}: dangling run marker')
    if not examples:
        raise ValueError(f'{source}: no executable blocks')
    return {name: '// Generated from Markdown; edit the document, not this file.\n' + '\n'.join(blocks)
            for name, blocks in examples.items()}


def extract(text: str, source: str, example: str | None = None) -> str:
    examples = extract_examples(text, source)
    if example is None:
        if len(examples) != 1:
            raise ValueError(f'{source}: select --example from: {", ".join(examples)}')
        return next(iter(examples.values()))
    if example not in examples:
        raise ValueError(f'{source}: unknown example {example}; available: {", ".join(examples)}')
    return examples[example]


def repository_file(value: str, suffix: str) -> Path:
    path = (ROOT / value).resolve()
    if not path.is_relative_to(ROOT) or not path.is_file() or path.suffix != suffix:
        raise ValueError(f'Expected an existing repository-local {suffix} file: {value}')
    return path


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('document', help='Repository-relative Markdown path')
    parser.add_argument('--example', help='Independent example ID within the document')
    parser.add_argument('--reference', action='append', default=[], help='Explicit repository-local csproj reference')
    parser.add_argument('--dotnet', default='dotnet', help='SDK host executable')
    parser.add_argument('--generate-only', action='store_true')
    args = parser.parse_args()
    try:
        document = repository_file(args.document, '.md')
        references = [repository_file(value, '.csproj') for value in args.reference]
        source = document.relative_to(ROOT).as_posix()
        generated = extract(document.read_text(encoding='utf-8'), document.as_posix(), args.example)
        identity = hashlib.sha256((source + ':' + (args.example or '')).encode()).hexdigest()[:16]
        output = ROOT / 'artifacts' / 'markdown-examples' / identity
        output.mkdir(parents=True, exist_ok=True)
        (output / 'Program.cs').write_text(generated, encoding='utf-8')
        project = ET.Element('Project', Sdk='Microsoft.NET.Sdk')
        properties = ET.SubElement(project, 'PropertyGroup')
        for name, value in [('OutputType', 'Exe'), ('TargetFramework', 'net10.0'),
                            ('ImplicitUsings', 'enable'), ('IsPackable', 'false'),
                            ('UseSharedCompilation', 'false')]:
            ET.SubElement(properties, name).text = value
        items = ET.SubElement(project, 'ItemGroup')
        for reference in references:
            ET.SubElement(items, 'ProjectReference', Include=str(reference))
        project_path = output / 'Example.csproj'
        ET.indent(project, space='  ')
        ET.ElementTree(project).write(project_path, encoding='unicode')
        # NuGet.config declares this local feed even for managed-only examples.
        (ROOT / 'artifacts' / 'nuget').mkdir(parents=True, exist_ok=True)
        print(f'Generated {len(re.findall(r"^#line [0-9]", generated, re.MULTILINE))} blocks: {source}', flush=True)
        if args.generate_only:
            return 0
        return subprocess.run([args.dotnet, 'run', '--project', str(project_path),
                               '-c', 'Release', '--no-launch-profile'], cwd=ROOT, check=False).returncode
    except (ValueError, OSError) as error:
        print(error, file=sys.stderr)
        return 1


if __name__ == '__main__':
    sys.exit(main())
