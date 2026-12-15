"""Run distribution scenarios using published executables, never source projects."""
import argparse
import os
from pathlib import Path
import subprocess
import tempfile


def scenarios(settings, font):
    modes = [[], ['--di'], ['--host'], ['--host', '--di']]
    for sample in ['features/development/cef-helper.md#workflow', 'features/ui/webview.md#workflow']:
        yield 'DocumentationRunner', ['--id', sample, '--selfcheck'], False
    for scenario in [['--reload'], [], ['--recover'], ['--recover-stop']]:
        for mode in modes:
            yield 'Audio', scenario + mode, False
    for mode in [['--host'], ['--host', '--di']]:
        yield 'Audio', ['--recover-start-cancel', *mode], False
    for mode in modes:
        yield 'DocumentationRunner', ['--id', 'features/execution/README.md#workflow', *mode], False
    for sample in ['features/signals/async.md#async-lifetime', 'features/pipelines/README.md#workflow',
                   'features/composition/README.md#workflow', 'features/resources/README.md#public-api',
                   'features/diagnostics/README.md#workflow', 'features/animation/README.md#timeline',
                   'features/state-machines/README.md#connection', 'features/animation/state-machine.md#state-machine',
                   'features/ui/functions.md#workflow', 'features/ui/layout.md#workflow']:
        yield 'DocumentationRunner', ['--id', sample], False
    yield 'DocumentationRunner', ['--id', 'features/input/README.md#workflow', str(settings)], False
    yield 'DocumentationRunner', ['--id', 'features/ui/collections.md#workflow', str(font)], False
    yield 'DocumentationRunner', ['--id', 'features/audio/openal.md#workflow'], True
    for mode in [[], ['--host'], ['--reload'], ['--host', '--reload']]:
        yield 'Audio', ['--openal', *mode], True
    for mode in modes:
        yield 'DocumentationRunner', ['--id', 'features/audio/execution.md#workflow', *mode], True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--published-root', type=Path, required=True)
    parser.add_argument('--dotnet', default='dotnet')
    args = parser.parse_args()
    support = args.published_root.resolve()
    executables = {'DocumentationRunner': support / 'DocumentationRunner/Lumyte.Documentation.Runner.dll',
                   'Audio': support / 'Audio/Lumyte.Resources.Audio.IntegrationTests.dll'}
    font = support.parent / 'Lumyte.Documentation.Tests.Integration/Fonts/DejaVuSans.ttf'
    for path in [*executables.values(), font]:
        if not path.is_file():
            raise FileNotFoundError(path)
    with tempfile.TemporaryDirectory(prefix='lumyte-published-samples-') as work:
        for program, arguments, openal in scenarios(Path(work) / 'input.json', font):
            env = os.environ.copy()
            if openal:
                env.update(ALSOFT_DRIVERS='null', LUMYTE_OPENAL_TESTS='1')
            subprocess.run([args.dotnet, str(executables[program]), *arguments],
                           cwd=work, env=env, check=True, timeout=120)


if __name__ == '__main__':
    main()
