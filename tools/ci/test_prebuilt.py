"""Run: python3 -m unittest discover -s tools/ci -p 'test_prebuilt.py' -v."""
import io
import gzip
import zlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import tarfile
import tempfile
import unittest
from unittest.mock import patch

import prebuilt as p


class TransportTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.base = Path(self.temp.name)
        self.root = self.base / 'repo'
        self.root.mkdir()
        self.nuget = self.base / 'packages'
        self.archive = self.base / 'prebuilt.tar'
        self.env = patch.dict(os.environ, GITHUB_RUN_ID='123', GITHUB_RUN_ATTEMPT='2')
        self.env.start()
        self.addCleanup(self.env.stop)
        self.git('init', '-q')
        self.git('config', 'user.email', 'test@example.invalid')
        self.git('config', 'user.name', 'Test')
        self.put('src/project.cs', 'source')
        self.put('global.json', '{"sdk":{"version":"10.0.403"}}')
        self.git('add', '.')
        self.git('commit', '-qm', 'fixture')
        self.put('src/P/bin/Release/app', 'binary', 0o755)
        assets = {'packageFolders': {str(self.nuget) + os.sep: {}},
                  'libraries': {'Example/1.0': {'type': 'package', 'path': 'example/1.0'}}}
        self.put('src/P/obj/project.assets.json', json.dumps(assets))
        package = self.nuget / 'example/1.0/build/Example.targets'
        package.parent.mkdir(parents=True)
        package.write_text('import')
        self.put('artifacts/wgpu-native/liblumyte_wgpu_native.so', 'native')
        self.put('artifacts/dev-env/dxc/lib/libdxcompiler.so', 'dxc')
        self.expected = self.identity()

    def cpu_filter(self):
        self.put('tests/One/One.csproj', '<Project />')
        self.put('tests/Two/Two.csproj', '<Project />')
        self.put('Lumyte.slnx', '<Solution><Project Path="tests/One/One.csproj" /><Project Path="tests/Two/Two.csproj" /></Solution>')
        self.put('cpu.slnf', json.dumps({'solution': {
            'path': 'Lumyte.slnx', 'projects': ['tests/One/One.csproj', 'tests/Two/Two.csproj']}}))
        for project in ('One', 'Two'):
            for suffix in ('.dll', '.deps.json', '.runtimeconfig.json'):
                self.put('tests/' + project + '/bin/Release/net10.0/' + project + suffix, project + suffix)
            self.put('tests/' + project + '/bin/Release/net10.0/shared.dll', 'shared dependency')
        return self.root / 'cpu.slnf'

    def test_cpu_runtime_sends_one_folder_without_duplicate_dependencies(self):
        project_filter = self.cpu_filter()
        self.put('src/Unused/bin/Release/unrelated.dll', 'unrelated')
        self.put('artifacts/browser/graphics/wwwroot/index.html', 'browser')
        paths = p.collect(self.root, self.nuget, project_filter)
        self.assertEqual(sum(name.endswith('/shared.dll') for name in paths), 1)
        self.assertIn('workspace/artifacts/ci/cpu/bin/One.dll', paths)
        self.assertIn('workspace/artifacts/ci/cpu/bin/Two.dll', paths)
        self.assertFalse(any('/obj/' in name or name.startswith('nuget/') or '/browser/' in name for name in paths))
        shutil.rmtree(self.root / 'artifacts/ci/cpu')
        self.expected = self.identity()
        self.expected['kind'] = 'cpu'
        p.create(self.archive, self.root, self.nuget, self.expected, project_filter=project_filter)
        self.fresh()
        shutil.rmtree(self.root / 'tests')
        self.verify(extract=True)
        self.assertEqual((self.root / 'artifacts/ci/cpu/bin/shared.dll').read_text(), 'shared dependency')
        self.assertFalse(self.nuget.exists())
        self.assertFalse((self.root / 'tests').exists())

    def test_other_managed_lanes_share_one_runtime_without_restore_state(self):
        project_filter = self.cpu_filter()
        for lane in ('gpu', 'integration'):
            with self.subTest(lane=lane):
                expected = self.identity()
                expected['kind'] = lane
                archive = self.base / (lane + '.tar.gz')
                p.create(archive, self.root, self.nuget, expected, project_filter=project_filter)
                manifest = p.verify(archive, self.root, self.nuget, expected)
                names = list(manifest['entries'])
                self.assertEqual(sum(name.endswith('/shared.dll') for name in names), 1)
                self.assertIn('workspace/artifacts/ci/' + lane + '/bin/One.dll', names)
                self.assertFalse(any('/obj/' in name or name.startswith('nuget/') for name in names))

    def sdk_runtime(self):
        runtime = self.root / 'artifacts/ci/cpu-resolved/bin'
        for project in ('One', 'Two'):
            self.put('artifacts/ci/cpu-resolved/bin/' + project + '.dll', project + '.dll')
        self.put('artifacts/ci/cpu-resolved/bin/Lumyte.CpuRuntime.deps.json', '{"libraries":{}}')
        self.put('artifacts/ci/cpu-resolved/bin/shared.dll', 'SDK resolved dependency')
        return runtime

    def test_cpu_runtime_uses_sdk_dependency_selection_not_copy_order(self):
        project_filter = self.cpu_filter()
        self.put('tests/Two/bin/Release/net10.0/shared.dll', 'different project dependency')
        paths = p.collect_cpu(self.root, project_filter, 'Release', self.sdk_runtime())
        self.assertEqual(sum(name.endswith('/shared.dll') for name in paths), 1)
        self.assertEqual((self.root / 'artifacts/ci/cpu/bin/shared.dll').read_text(), 'SDK resolved dependency')

    def test_cpu_runtime_sdk_must_preserve_selected_test_assemblies(self):
        project_filter = self.cpu_filter()
        runtime = self.sdk_runtime()
        (runtime / 'Two.dll').write_text('wrong selected test assembly')
        with self.assertRaisesRegex(p.Invalid, 'changed selected test assembly'):
            p.collect_cpu(self.root, project_filter, 'Release', runtime)

    def test_cpu_runtime_sdk_does_not_override_conflicting_test_data(self):
        project_filter = self.cpu_filter()
        runtime = self.sdk_runtime()
        self.put('artifacts/ci/cpu-resolved/bin/settings.xml', 'SDK copied test data')
        self.put('tests/Two/bin/Release/net10.0/settings.xml', 'different test data')
        with self.assertRaisesRegex(p.Invalid, 'conflicting CPU output: settings.xml'):
            p.collect_cpu(self.root, project_filter, 'Release', runtime)

    def test_cpu_runtime_rejects_conflicting_dependency_versions(self):
        project_filter = self.cpu_filter()
        self.put('tests/Two/bin/Release/net10.0/shared.dll', 'incompatible version')
        with self.assertRaisesRegex(p.Invalid, 'conflicting CPU output: shared.dll'):
            p.collect(self.root, self.nuget, project_filter)

    def test_cpu_runtime_rejects_missing_selected_assembly(self):
        project_filter = self.cpu_filter()
        (self.root / 'tests/Two/bin/Release/net10.0/Two.dll').unlink()
        with self.assertRaisesRegex(p.Invalid, 'missing CPU runtime output'):
            p.collect(self.root, self.nuget, project_filter)

    def test_cpu_runtime_rejects_unclassified_filter_root(self):
        project_filter = self.cpu_filter()
        data = json.loads(project_filter.read_text())
        data['solution']['projects'] = ['src/P/P.csproj']
        project_filter.write_text(json.dumps(data))
        with self.assertRaisesRegex(p.Invalid, 'canonical solution'):
            p.collect(self.root, self.nuget, project_filter)

    def test_published_runtime_and_generator_closure(self):
        for name in ('artifacts/browser/graphics/wwwroot/_framework/main.wasm',
                     'artifacts/audio-browser/wwwroot/index.html',
                     'artifacts/execution-aot/Lumyte.Execution.Sample',
                     'artifacts/dev-env/mesa-26.2.4/x64/vulkan_lvp.dll',
                     'artifacts/svg-usvg/native/liblumyte_svg_usvg.so',
                     'src/P/obj/Release/generated/Generator.cs',
                     'benchmarks/Core/Benchmark/obj/project.assets.json.copy'):
            self.put(name, 'required', 0o755 if '-aot/' in name else 0o644)
        self.put('artifacts/text-parley/native/cargo/release/cache', 'excluded')
        paths = p.collect(self.root, self.nuget)
        self.assertIn('workspace/artifacts/execution-aot/Lumyte.Execution.Sample', paths)
        self.assertIn('workspace/artifacts/browser/graphics/wwwroot/_framework/main.wasm', paths)
        self.assertIn('workspace/artifacts/dev-env/mesa-26.2.4/x64/vulkan_lvp.dll', paths)
        self.assertFalse(any('/cargo/' in name for name in paths))
        self.create()
        self.fresh()
        self.verify(extract=True)
        self.assertTrue((self.root / 'artifacts/execution-aot/Lumyte.Execution.Sample').stat().st_mode & 0o111)

    def git(self, *args):
        return subprocess.check_output(['git', '-C', str(self.root), *args], stderr=subprocess.DEVNULL)

    def put(self, name, content, mode=0o644):
        dest = self.root / name
        dest.parent.mkdir(parents=True, exist_ok=True)
        dest.write_text(content)
        dest.chmod(mode)
        return dest

    def identity(self):
        return p.identity(self.root, self.nuget, 'linux-x64', 'Release', '10.0.403')

    def create(self):
        p.create(self.archive, self.root, self.nuget, self.expected)

    def fresh(self):
        for name in ('src/P', 'artifacts'):
            shutil.rmtree(self.root / name)
        shutil.rmtree(self.nuget)

    def verify(self, expected=None, extract=False):
        return p.verify(self.archive, self.root, self.nuget,
                        self.expected if expected is None else expected, extract)

    def rewrite(self, mutate):
        with tarfile.open(self.archive) as tf:
            records = [(m, tf.extractfile(m).read() if m.isfile() else None) for m in tf]
        manifest = json.loads(records[0][1])
        mutate(manifest, records)
        records[0] = (records[0][0], p.canonical(manifest))
        with tarfile.open(self.archive, 'w') as tf:
            for info, data in records:
                if data is not None:
                    info.size = len(data)
                tf.addfile(info, io.BytesIO(data) if data is not None else None)

    def test_fresh_extract_modes_symlinks_and_package_imports(self):
        os.symlink('app', self.root / 'src/P/bin/Release/app-link')
        self.create()
        self.fresh()
        self.verify(extract=True)
        self.assertEqual((self.root / 'src/P/bin/Release/app').stat().st_mode & 0o777, 0o755)
        self.assertEqual((self.root / 'src/P/bin/Release/app-link').read_text(), 'binary')
        self.assertEqual((self.nuget / 'example/1.0/build/Example.targets').read_text(), 'import')
        self.verify(extract=True)  # identical destinations are idempotent

    def test_sdk_installation_path_is_not_identity(self):
        with patch.dict(os.environ, DOTNET_ROOT='/producer/sdk',
                        LUMYTE_PREBUILT_SDK_ROOT='/legacy/producer/sdk'):
            self.expected = self.identity()
            self.create()
        self.fresh()
        with patch.dict(os.environ, DOTNET_ROOT='/consumer/sdk',
                        LUMYTE_PREBUILT_SDK_ROOT='/legacy/consumer/sdk'):
            consumer = self.identity()
            self.assertEqual(self.expected, consumer)
            self.verify(consumer, extract=True)
        self.assertNotIn('sdk_root', consumer)
        self.assertEqual(consumer['sdk'], '10.0.403')

    def delta_archive(self):
        self.base_name = 'nuget/example/1.0/build/Example.targets'
        self.base_file = self.nuget / 'example/1.0/build/Example.targets'
        base = self.base / 'nuget-base.json'
        base.write_text(json.dumps({self.base_name: p.describe(self.base_file, self.base_name)}))
        p.create(self.archive, self.root, self.nuget, self.expected, base)

    def seed_base(self, content='import'):
        self.base_file = self.nuget / 'example/1.0/build/Example.targets'
        self.base_file.parent.mkdir(parents=True, exist_ok=True)
        self.base_file.write_text(content)

    def test_delta_omits_base_bytes_and_preserves_full_identity(self):
        self.delta_archive()
        with tarfile.open(self.archive) as tf:
            self.assertNotIn(self.base_name, tf.getnames())
            manifest = json.load(tf.extractfile('manifest.json'))
            self.assertEqual(manifest['version'], 2)
            self.assertEqual(manifest['external'], [self.base_name])
            self.assertIn(self.base_name, manifest['entries'])
        self.fresh()
        self.seed_base()
        self.verify(extract=True)
        self.assertEqual((self.root / 'src/P/bin/Release/app').read_text(), 'binary')
        self.verify(extract=True)

    def test_delta_missing_or_changed_cache_fails_before_writes(self):
        for content in (None, 'tampered'):
            with self.subTest(content=content):
                if self.archive.exists():
                    self.archive.unlink()
                self.seed_base()
                self.delta_archive()
                self.fresh()
                if content is not None:
                    self.seed_base(content)
                with self.assertRaisesRegex(p.Invalid, 'base NuGet'):
                    self.verify(extract=True)
                self.assertFalse((self.root / 'src/P').exists())
                # Recreate fixture product outputs for the next producer.
                self.put('src/P/bin/Release/app', 'binary', 0o755)
                (self.root / 'artifacts').mkdir(exist_ok=True)
                assets = {'packageFolders': {str(self.nuget) + os.sep: {}},
                          'libraries': {'Example/1.0': {'type': 'package', 'path': 'example/1.0'}}}
                self.put('src/P/obj/project.assets.json', json.dumps(assets))

    def test_delta_additional_package_files_remain_in_payload(self):
        self.delta_archive()
        self.archive.unlink()
        (self.base_file.parent / 'PR.targets').write_text('new PR dependency')
        self.delta_archive()
        with tarfile.open(self.archive) as tf:
            self.assertNotIn(self.base_name, tf.getnames())
            self.assertIn('nuget/example/1.0/build/PR.targets', tf.getnames())
        self.fresh()
        self.seed_base()
        self.verify(extract=True)
        self.assertEqual((self.base_file.parent / 'PR.targets').read_text(), 'new PR dependency')

    def test_delta_cannot_externalize_workspace_or_unknown_entries(self):
        for name in ('workspace/src/P/bin/Release/app', 'nuget/example/1.0/missing'):
            with self.subTest(name=name):
                if self.archive.exists():
                    self.archive.unlink()
                self.delta_archive()
                self.rewrite(lambda manifest, records: manifest.update(external=[name]))
                with self.assertRaises(p.Invalid):
                    self.verify(extract=True)

    def test_delta_rejects_duplicate_external_and_legacy_version(self):
        self.delta_archive()
        self.rewrite(lambda manifest, records: manifest.update(external=[self.base_name] * 2))
        with self.assertRaisesRegex(p.Invalid, 'external entries'):
            self.verify(extract=True)
        self.archive.unlink()
        self.delta_archive()
        self.rewrite(lambda manifest, records: manifest.update(version=1))
        with self.assertRaisesRegex(p.Invalid, 'manifest v2'):
            self.verify(extract=True)

    def test_delta_cannot_use_symlink_cache_file(self):
        self.delta_archive()
        self.base_file.unlink()
        other = self.base / 'outside'
        other.write_text('import')
        os.symlink(other, self.base_file)
        with self.assertRaisesRegex(p.Invalid, 'base NuGet'):
            self.verify(extract=True)

    def test_missing_archive(self):
        with self.assertRaises(FileNotFoundError):
            self.verify(extract=True)

    def test_missing_outputs_or_package_fail(self):
        shutil.rmtree(self.nuget)
        with self.assertRaises(p.Invalid):
            self.create()
        self.assertFalse(self.archive.exists())

    def test_identity_diagnostics_name_only_differing_fields_and_safe_values(self):
        with self.assertRaises(p.Invalid) as caught:
            p.require_identity({'rid': 'win-x64', 'sdk_root': 'D:/SDK'},
                               {'rid': 'win-x64', 'sdk_root': 'D:/Other'})
        self.assertIn("'sdk_root': producer='D:/SDK'; consumer='D:/Other'", str(caught.exception))
        self.assertNotIn("'rid'", str(caught.exception))

    def test_all_identity_mismatches_before_writes(self):
        self.create()
        self.fresh()
        for field in self.expected:
            with self.subTest(field=field):
                wrong = dict(self.expected, **{field: 'wrong'})
                with self.assertRaisesRegex(p.Invalid, 'identity mismatch'):
                    self.verify(wrong, extract=True)
        self.assertFalse((self.root / 'src/P').exists())

    def test_generated_schema_changes_allow_fresh_extraction(self):
        schema = self.put('.fallout/build.schema.json', '{\n  "schema": 1\n}\n')
        self.git('add', '.fallout/build.schema.json')
        self.git('commit', '-qm', 'schema fixture')
        self.expected = self.identity()
        self.create()
        # Reuse one producer archive in fresh consumers at the same actual HEAD.
        for content in (b'{\r\n  "schema": 1\r\n}\r\n',
                        b'{"schema": 2, "description": "regenerated"}\n', None):
            with self.subTest(content=content):
                for directory in (self.root / 'src/P', self.root / 'artifacts', self.nuget):
                    if directory.exists():
                        shutil.rmtree(directory)
                if content is None:
                    schema.unlink()
                else:
                    schema.write_bytes(content)
                consumer = self.identity()
                self.assertEqual(self.expected, consumer)
                self.verify(consumer, extract=True)
                self.assertEqual((self.root / 'src/P/bin/Release/app').read_text(), 'binary')
                self.assertEqual((self.nuget / 'example/1.0/build/Example.targets').read_text(), 'import')
                # Extraction neither transports nor restores the tracked schema.
                self.assertEqual(schema.read_bytes() if schema.exists() else None, content)

    def test_only_exact_generated_schema_path_is_excluded_before_writes(self):
        files = {
            'src/project.cs': b'source',
            'build/Build.Parameters.cs': b'public string Parameter = "old";\n',
            'global.json': b'{"sdk":{"version":"10.0.403"}}',
            '.fallout/settings.json': b'{"setting": 1}\r\n',
            '.fallout/nested/build.schema.json': b'{"schema": 1}\n',
            '.fallout/build.schema.json.extra': b'{"schema": 1}\n',
            'src/binary.dat': b'\0binary\r\n',
        }
        for name, data in files.items():
            self.put(name, '').write_bytes(data)
        self.git('add', *files)
        self.git('commit', '-qm', 'strict source fixtures')
        self.expected = self.identity()
        self.create()
        self.fresh()
        for name, original in files.items():
            with self.subTest(path=name):
                path = self.root / name
                # Newline-only changes outside the exact exception stay byte-bound.
                path.write_bytes(original.replace(b'\r\n', b'\n') if b'\r\n' in original
                                 else original + b'changed')
                with self.assertRaisesRegex(p.Invalid, 'identity mismatch.*source_sha256'):
                    self.verify(self.identity(), extract=True)
                self.assertFalse((self.root / 'src/P').exists())
                self.assertFalse((self.root / 'artifacts').exists())
                self.assertFalse(self.nuget.exists())
                path.write_bytes(original)
        path = self.root / 'build/Build.Parameters.cs'
        path.chmod(0o755)
        with self.assertRaisesRegex(p.Invalid, 'identity mismatch.*source_sha256'):
            self.verify(self.identity(), extract=True)
        self.assertFalse((self.root / 'src/P').exists())
        self.assertFalse((self.root / 'artifacts').exists())
        self.assertFalse(self.nuget.exists())

    def test_dirty_source_and_actual_head(self):
        before = self.identity()
        self.put('src/project.cs', 'dirty')
        self.assertNotEqual(before['source_sha256'], self.identity()['source_sha256'])
        self.assertEqual(before['head'], self.identity()['head'])
        self.git('add', '.')
        self.git('commit', '-qm', 'changed')
        self.assertNotEqual(before['head'], self.identity()['head'])

    def test_consumer_retry_accepts_same_run_original_producer(self):
        with patch.dict(os.environ, GITHUB_RUN_ATTEMPT='1'):
            self.create()
        self.fresh()
        with patch.dict(os.environ, GITHUB_RUN_ATTEMPT='2'):
            manifest = self.verify(self.identity(), extract=True)
        self.assertEqual(manifest['producer_attempt'], '1')
        self.assertEqual((self.root / 'src/P/bin/Release/app').read_text(), 'binary')

    def test_rerun_producer_replaces_same_named_transport(self):
        self.create()
        # upload-artifact overwrite replaces the old named artifact, never merges it.
        self.archive.unlink()
        self.put('src/P/bin/Release/app', 'rerun binary', 0o755)
        with patch.dict(os.environ, GITHUB_RUN_ATTEMPT='2'):
            self.create()
        self.fresh()
        with patch.dict(os.environ, GITHUB_RUN_ATTEMPT='3'):
            manifest = self.verify(self.identity(), extract=True)
        self.assertEqual(manifest['producer_attempt'], '2')
        self.assertEqual((self.root / 'src/P/bin/Release/app').read_text(), 'rerun binary')

    def test_external_icd_dependency_checked_after_runtime_provisioning(self):
        driver = self.base / 'fresh-system/usr/lib/libvulkan_lvp.so'
        self.put('artifacts/dev-env/lavapipe.json',
                 json.dumps({'ICD': {'library_path': str(driver)}}))
        self.create()
        self.fresh()
        # Archive integrity and extraction do not assume producer OS packages.
        self.verify(extract=True)
        with self.assertRaisesRegex(p.Invalid, 'missing system lavapipe'):
            p.verify(self.archive, self.root, self.nuget, self.expected, check_runtime=True)
        driver.parent.mkdir(parents=True)
        driver.write_text('runtime installed by package manager')
        p.verify(self.archive, self.root, self.nuget, self.expected, check_runtime=True)

    def test_extract_checks_external_runtime_before_any_payload_writes(self):
        driver = self.base / 'fresh-system/usr/lib/libvulkan_lvp.so'
        self.put('artifacts/dev-env/lavapipe.json',
                 json.dumps({'ICD': {'library_path': str(driver)}}))
        self.create()
        self.fresh()
        with self.assertRaisesRegex(p.Invalid, 'missing system lavapipe'):
            p.verify(self.archive, self.root, self.nuget, self.expected,
                     extract=True, check_runtime=True)
        self.assertFalse((self.root / 'artifacts/dev-env/lavapipe.json').exists())
        driver.parent.mkdir(parents=True)
        driver.write_text('runtime installed by package manager')
        p.verify(self.archive, self.root, self.nuget, self.expected,
                 extract=True, check_runtime=True)
        self.assertTrue((self.root / 'artifacts/dev-env/lavapipe.json').is_file())

    def test_missing_run_identity(self):
        with patch.dict(os.environ, GITHUB_RUN_ID=''):
            with self.assertRaises(p.Invalid):
                self.identity()

    def test_corrupt_hash_fails_before_any_extraction(self):
        self.create()
        self.fresh()
        def corrupt(manifest, records):
            records[-1] = (records[-1][0], b'corrupt')
        self.rewrite(corrupt)
        with self.assertRaises(p.Invalid):
            self.verify(extract=True)
        self.assertFalse((self.root / 'src/P').exists())

    def test_unknown_existing_file_never_overwritten(self):
        self.create()
        self.put('src/P/bin/Release/app', 'unknown')
        with self.assertRaisesRegex(p.Invalid, 'overwrite'):
            self.verify(extract=True)
        self.assertEqual((self.root / 'src/P/bin/Release/app').read_text(), 'unknown')

    def test_source_payload_never_allowed(self):
        self.create()
        def change(manifest, records):
            old = records[1][0].name
            new = 'workspace/src/project.cs'
            manifest['entries'][new] = manifest['entries'].pop(old)
            records[1][0].name = new
        self.rewrite(change)
        with self.assertRaises(p.Invalid):
            self.verify(extract=True)
        self.assertEqual((self.root / 'src/project.cs').read_text(), 'source')

    def test_tracked_file_inside_bin_never_allowed(self):
        self.git('add', 'src/P/bin/Release/app')
        with self.assertRaisesRegex(p.Invalid, 'tracked payload'):
            self.create()

    def test_traversal_absolute_and_unknown_names(self):
        for name in ('../escape', '/tmp/escape', 'workspace/src/P/bin/../escape',
                     'workspace/artifacts/build/tools/secret', 'workspace/.git/config',
                     'nuget/example/1.0/../../escape', 'workspace/C:/file',
                     'workspace/src/P/bin/CON', 'workspace/src/P/bin/trailing.',
                     'workspace/src/P/bin/control' + chr(10)):
            with self.subTest(name=name):
                with self.assertRaises(p.Invalid):
                    p.target(name, self.root, self.nuget)

    def test_escaping_dangling_and_cyclic_symlinks(self):
        link = self.root / 'src/P/bin/Release/link'
        for value in ('/etc/passwd', '../../../../../../escape', 'missing', 'link'):
            with self.subTest(value=value):
                link.symlink_to(value)
                with self.assertRaises(p.Invalid):
                    self.create()
                link.unlink()

    def test_existing_symlink_ancestor(self):
        self.create()
        self.fresh()
        outside = self.base / 'outside'
        outside.mkdir()
        (self.root / 'src/P').symlink_to(outside, target_is_directory=True)
        with self.assertRaises(p.Invalid):
            self.verify(extract=True)
        self.assertEqual(list(outside.iterdir()), [])

    def test_special_modes_rejected(self):
        (self.root / 'src/P/bin/Release/app').chmod(0o4755)
        with self.assertRaises(p.Invalid):
            self.create()

    def test_duplicate_extra_missing_and_hardlink_members(self):
        self.create()
        original = self.archive.read_bytes()
        for kind in ('duplicate', 'extra', 'missing', 'hardlink'):
            self.archive.write_bytes(original)
            def change(manifest, records):
                if kind == 'missing':
                    records.pop()
                elif kind == 'duplicate':
                    records.append(records[-1])
                elif kind == 'extra':
                    info = tarfile.TarInfo('extra')
                    records.append((info, b''))
                else:
                    records[-1][0].type = tarfile.LNKTYPE
                    records[-1][0].linkname = records[1][0].name
                    records[-1] = (records[-1][0], None)
            self.rewrite(change)
            with self.subTest(kind=kind), self.assertRaises(p.Invalid):
                self.verify()

    def test_toolcaches_profiles_and_cargo_targets_excluded(self):
        for path in ('artifacts/build/tools/cargo/credentials.toml',
                     'artifacts/dev-env/dotnet-home/.nuget/NuGet.Config',
                     'artifacts/wgpu-native/target/debug/cache',
                     'artifacts/wgpu-native/source.tar.gz',
                     'artifacts/dev-env/mise/cache/http:dotnet/state',
                     'artifacts/dev-env/mise/cache/http:dotnet/toolchain:metadata',
                     'artifacts/dev-env/nuget-packages/unused/1.0/private:state'):
            self.put(path, 'secret')
        self.create()
        entries = self.verify()['entries']
        self.assertFalse(any('secret' in n or 'credentials' in n or 'target/debug' in n
                             or 'dotnet-home' in n or 'source.tar' in n for n in entries))

    def test_mise_private_cache_is_not_a_transport_candidate(self):
        # The previous broad artifacts/dev-env traversal passed this private
        # backend state path through portable payload validation and failed.
        self.put('artifacts/dev-env/mise/cache/http:dotnet/backend:state', 'private cache')
        paths = p.collect(self.root, self.nuget)
        self.assertFalse(any('/mise/' in name for name in paths))
        self.assertTrue(any(name.startswith('nuget/example/1.0/') for name in paths))

    def test_unsafe_real_output_fails_with_escaped_filename(self):
        bad = 'src/P/bin/Release/invalid:name' + chr(10)
        self.put(bad, 'payload')
        with self.assertRaises(p.Invalid) as caught:
            p.collect(self.root, self.nuget)
        self.assertIn(repr('workspace/' + bad), str(caught.exception))
        self.assertNotIn(chr(10), str(caught.exception))

    def test_windows_root_equivalence_is_not_relocation(self):
        p.require_package_root({'packageFolders': {'d:/A/Repo/artifacts/packages/': {}}},
                               'D:/a/repo/artifacts/packages', 'fixture', windows=True)
        for folders in ({'D:/other/packages': {}},
                        {'D:/a/repo/artifacts/packages': {}, 'C:/VisualStudio/Fallback': {}}):
            with self.assertRaisesRegex(p.Invalid, 'declared=.*expected='):
                p.require_package_root({'packageFolders': folders},
                                       'D:/a/repo/artifacts/packages', 'fixture', windows=True)
        with self.assertRaises(p.Invalid):
            p.require_package_root({'packageFolders': {'/repo/Packages': {}}},
                                   '/repo/packages', 'fixture', windows=False)

    def test_shader_helper_exact_project_outputs_and_assets_are_transferred(self):
        self.put('tools/shaders/Lumyte.ShaderCompiler/bin/Release/net10.0/Lumyte.ShaderCompiler.dll', 'helper')
        self.put('tools/shaders/Lumyte.ShaderCompiler/obj/project.assets.json',
                 (self.root / 'src/P/obj/project.assets.json').read_text())
        self.put('tools/setup/private/bin/secret', 'excluded')
        self.create()
        entries = self.verify()['entries']
        self.assertIn('workspace/tools/shaders/Lumyte.ShaderCompiler/obj/project.assets.json', entries)
        self.assertIn('workspace/tools/shaders/Lumyte.ShaderCompiler/bin/Release/net10.0/Lumyte.ShaderCompiler.dll', entries)
        self.assertFalse(any('tools/setup/private' in name for name in entries))
        self.assertTrue(any(name.startswith('nuget/example/1.0/') for name in entries))
        shutil.rmtree(self.root / 'tools/shaders/Lumyte.ShaderCompiler')
        self.fresh()
        self.verify(extract=True)
        self.assertTrue((self.root / 'tools/shaders/Lumyte.ShaderCompiler/obj/project.assets.json').is_file())
        self.assertEqual((self.root / 'tools/shaders/Lumyte.ShaderCompiler/bin/Release/net10.0/Lumyte.ShaderCompiler.dll').read_text(), 'helper')

    def test_documentation_tool_metadata_and_package_closure_are_transferred(self):
        projects = ('tools/docs/Lumyte.Documentation.Site',
                    'tools/markdown/Lumyte.Documentation.Generators')
        package = self.nuget / 'markdig/1.6.0/lib/net10.0/Markdig.dll'
        package.parent.mkdir(parents=True)
        package.write_text('markdown parser')
        assets = json.dumps({'packageFolders': {str(self.nuget) + os.sep: {}},
                             'libraries': {'Markdig/1.6.0': {'type': 'package', 'path': 'markdig/1.6.0'}}})
        for project in projects:
            self.put(project + '/bin/Release/net10.0/helper.dll', 'helper')
            self.put(project + '/obj/project.assets.json',
                     assets)
            self.put(project + '/private/secret', 'excluded')
        self.create()
        entries = self.verify()['entries']
        self.assertIn('nuget/markdig/1.6.0/lib/net10.0/Markdig.dll', entries)
        for project in projects:
            self.assertIn('workspace/' + project + '/obj/project.assets.json', entries)
            self.assertIn('workspace/' + project + '/bin/Release/net10.0/helper.dll', entries)
            self.assertFalse(any(project + '/private' in name for name in entries))
            self.assertFalse(p.allowed('workspace/' + project + '/Program.cs'))
            shutil.rmtree(self.root / project)
        self.fresh()
        self.verify(extract=True)
        for project in projects:
            self.assertTrue((self.root / project / 'obj/project.assets.json').is_file())
            self.assertEqual((self.root / project / 'bin/Release/net10.0/helper.dll').read_text(), 'helper')

    def test_wrong_nuget_root_in_assets(self):
        self.put('src/P/obj/project.assets.json', json.dumps({'packageFolders': {'/wrong/': {}}}))
        with self.assertRaisesRegex(p.Invalid, 'packageFolders'):
            self.create()


class GzipTransportTests(TransportTests):
    """Run every path/hash/closure/identity regression through gzip as well."""

    def setUp(self):
        super().setUp()
        self.archive = self.base / 'prebuilt.tar.gz'

    def rewrite(self, mutate):
        super().rewrite(mutate)
        self.archive.write_bytes(gzip.compress(self.archive.read_bytes(), compresslevel=1))

    def test_crc_corruption_and_truncation_fail_before_any_writes(self):
        self.create()
        original = self.archive.read_bytes()
        self.fresh()
        corrupt = bytearray(original)
        corrupt[-8] ^= 1
        broken_block = bytearray(original)
        broken_block[12] ^= 255
        for data in (bytes(corrupt), bytes(broken_block), original[:-1], original[:-8], original[:len(original) // 2]):
            with self.subTest(size=len(data)):
                self.archive.write_bytes(data)
                with self.assertRaises((p.Invalid, OSError, EOFError, tarfile.TarError, zlib.error)):
                    self.verify(extract=True)
                self.assertFalse((self.root / 'src/P').exists())
                self.assertFalse(self.nuget.exists())

    def test_exactly_two_forward_passes_without_raw_spool(self):
        self.create()
        self.fresh()
        with patch.object(p, 'read_archive', wraps=p.read_archive) as passes, \
                patch.object(tarfile.TarFile, 'getmembers', side_effect=AssertionError('must stream')):
            self.verify(extract=True)
        self.assertEqual(passes.call_count, 2)
        self.assertEqual(self.archive.read_bytes()[:2], bytes((31, 139)))
        self.assertEqual(list(self.base.glob('*.tar')), [])


if __name__ == '__main__':
    unittest.main()
