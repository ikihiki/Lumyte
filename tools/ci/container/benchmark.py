#!/usr/bin/env python3
"""Local paired runtime-provisioning experiment, not a full hosted-CI benchmark.
Requires Docker. Only creates owned temporary source/result trees and local images.
No registry push, production CI changes, or cache pruning. JSON retains all samples.
"""
import argparse
import json
import os
from pathlib import Path
import statistics
import subprocess
import tempfile
import time


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--base', default='mcr.microsoft.com/dotnet/sdk:10.0.403-noble')
    parser.add_argument('--repeats', type=int, default=3)
    parser.add_argument('--output', type=Path, required=True)
    args = parser.parse_args()
    if args.repeats < 1:
        parser.error('--repeats must be positive')
    repo = Path(__file__).resolve().parents[3]
    out = args.output.absolute()
    out.mkdir(parents=True, exist_ok=False)
    root = Path(tempfile.mkdtemp(prefix='lumyte-container-', dir=out))
    source = root / 'workspace'
    source.mkdir()
    tag = 'lumyte-ci-runtime:experiment-' + root.name.rsplit('-', 1)[-1]
    report = {'scope': 'local runtime provisioning + prebuilt Memory tests; not full CI',
              'source_commit': subprocess.check_output(['git', 'rev-parse', 'HEAD'], cwd=repo, text=True).strip(),
              'image': tag, 'base': args.base, 'samples': []}

    def run(label, command):
        start = time.monotonic()
        with (out / (label + '.log')).open('w') as log:
            result = subprocess.run(command, cwd=repo, stdout=log, stderr=subprocess.STDOUT)
        seconds = round(time.monotonic() - start, 3)
        report[label + '_seconds'] = seconds
        (out / 'result.json').write_text(json.dumps(report, indent=2) + '\n')
        if result.returncode:
            raise RuntimeError(f'{label} failed ({result.returncode}); see {out / (label + ".log")}')
        print(f'{label}: {seconds}s', flush=True)
        return seconds

    run('base_pull', ['docker', 'pull', args.base])
    report['base_digest'] = subprocess.check_output(
        ['docker', 'image', 'inspect', args.base, '--format', '{{index .RepoDigests 0}}'], text=True).strip()
    # Build from a tiny context, never send local source secrets or bin/obj to Docker.
    context = root / 'context'
    (context / 'tools/setup').mkdir(parents=True)
    for name in ('environment.sh', 'ci-apt.sh', 'install-ci-runtime.sh'):
        (context / 'tools/setup' / name).write_bytes((repo / 'tools/setup' / name).read_bytes())
    (context / 'Dockerfile').write_bytes((repo / 'tools/ci/container/Dockerfile').read_bytes())
    run('image_build', ['docker', 'build', '--build-arg', 'BASE_IMAGE=' + report['base_digest'], '-t', tag, str(context)])
    report['image_bytes'] = int(subprocess.check_output(
        ['docker', 'image', 'inspect', tag, '--format', '{{.Size}}'], text=True))
    # An archived source snapshot and one producer serve both arms at identical paths.
    archive = subprocess.check_output(['git', 'archive', 'HEAD'], cwd=repo)
    subprocess.run(['tar', '-xf', '-', '-C', str(source)], input=archive, check=True)
    (source / 'artifacts/nuget').mkdir(parents=True, exist_ok=True)
    common = ['docker', 'run', '--rm', '-v', str(source) + ':/workspace', '-w', '/workspace',
              '-e', 'DOTNET_CLI_HOME=/tmp/dotnet-home', '-e', 'DOTNET_CLI_TELEMETRY_OPTOUT=1',
              '-e', 'DOTNET_NOLOGO=1', '-e', 'MSBUILDDISABLENODEREUSE=1',
              '-e', 'NUGET_PACKAGES=/workspace/artifacts/dev-env/nuget-packages']
    project = 'tests/Core/Lumyte.Memory.Tests'
    run('producer', common + [args.base, 'bash', '-euc',
        'test "$(dotnet --version)" = 10.0.403; dotnet build ' + project +
        ' -c Release -p:UseSharedCompilation=false -p:GenerateDocumentationFile=false'
        ' -p:EnforceCodeStyleInBuild=false -p:TreatWarningsAsErrors=false -p:RunAnalyzers=false'])
    test = ('test "$(dotnet --version)" = 10.0.403; export LUMYTE_PREBUILT_CONSUMER=1; '
            'dotnet test ' + project + ' -c Release --no-build --no-restore --logger '
            "'trx;LogFileName=memory.trx' --results-directory /workspace/artifacts/container-benchmark/")
    for n in range(args.repeats):
        # Alternate order to reduce systematic warm-cache/order bias.
        for arm in (('baseline', 'prepared') if n % 2 == 0 else ('prepared', 'baseline')):
            image = args.base if arm == 'baseline' else tag
            setup = 'bash tools/setup/install-ci-runtime.sh native; ' if arm == 'baseline' else ''
            label = f'{arm}_{n + 1}'
            seconds = run(label, common + [image, 'bash', '-euc', setup + test + label])
            report['samples'].append({'arm': arm, 'iteration': n + 1, 'seconds': seconds})
    medians = {arm: statistics.median(x['seconds'] for x in report['samples'] if x['arm'] == arm)
               for arm in ('baseline', 'prepared')}
    report['medians_seconds'] = medians
    report['median_saved_seconds'] = round(medians['baseline'] - medians['prepared'], 3)
    report['limitations'] = ['Both image arms are local-cached; cold custom-image pull is NOT measured.',
                            'Baseline measures runtime APT setup, not full mise/tool setup.',
                            'Memory test subset only; no GPU/browser/AOT/Windows validation.',
                            'First build and base pull excluded from per-job medians; reported separately.']
    (out / 'result.json').write_text(json.dumps(report, indent=2) + '\n')
    print(json.dumps(report, indent=2))


if __name__ == '__main__':
    main()
