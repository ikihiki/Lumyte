"""Dependency keys, immutable lookup/publication, and explicit safe fallback."""
import hashlib
import importlib.util
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import Mock, patch
from urllib.error import HTTPError

spec = importlib.util.spec_from_file_location('image_map', Path(__file__).parent / 'container/image-map.py')
m = importlib.util.module_from_spec(spec)
spec.loader.exec_module(m)
KEY = 'deps-v1-' + 'a' * 64
REF = 'ghcr.io/owner/repo/ci-native-dependencies@sha256:' + 'b' * 64


class ImageKeyTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        subprocess.run(['git', 'init', '-q', str(self.root)], check=True)
        self.put('tools/ci/container/image-policy.json', '{"schema":1,"epoch":1,"platform":"linux/amd64"}')
        self.put('global.json', '{"sdk":{"version":"10.0.403"}}')
        self.put('src/Product.cs', 'source')
        self.put('src/P.csproj', '<Project />')
        self.put('native/P/Cargo.lock', 'lock')
        self.put('build/Build.Prefetch.cs', 'recipe')
        self.put('Directory.Packages.props', '<Project />')

    def put(self, name, value):
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text(value)
        subprocess.run(['git', '-C', str(self.root), 'add', name], check=True)

    def test_product_source_changes_do_not_require_an_image_update(self):
        before = m.dependency_key(self.root, 'native')
        self.put('src/Product.cs', 'new product')
        self.put('src/P.csproj', '<Project><PropertyGroup /></Project>')
        self.put('Directory.Build.props', '<Project />')
        self.put('samples/Browser.targets', '<Project />')
        self.assertEqual(before, m.dependency_key(self.root, 'native'))
        self.assertNotEqual(before, m.dependency_key(self.root, 'browser'))

    def test_product_package_and_native_recipe_changes_do_not_invalidate_environment(self):
        for name in ('native/P/Cargo.lock', 'Directory.Packages.props', 'build/Build.Prefetch.cs'):
            before = m.dependency_key(self.root, 'native')
            self.put(name, 'new inputs')
            self.assertEqual(before, m.dependency_key(self.root, 'native'))
        before = m.dependency_key(self.root, 'native')
        self.put('tools/ci/container/image-policy.json', '{"schema":1,"epoch":2,"platform":"linux/amd64"}')
        self.assertNotEqual(before, m.dependency_key(self.root, 'native'))

    def test_native_producer_recipe_changes_do_not_invalidate_environment(self):
        for name in ('build/Build.Dxc.cs', 'build/Build.RustTools.cs',
                     'build/CargoToolchainAdapter.cs', 'build/CMakeToolchainAdapter.cs'):
            with self.subTest(recipe=name):
                before = {profile: m.dependency_key(self.root, profile)
                          for profile in ('native', 'browser', 'native-arm64')}
                self.put(name, 'updated native tool recipe')
                for profile, key in before.items():
                    self.assertEqual(key, m.dependency_key(self.root, profile))

    def test_environment_installer_and_tool_versions_invalidate_every_profile(self):
        for name in ('mise.toml', 'mise.lock', 'tools/setup/setup.sh', 'tools/setup/setup-os.sh'):
            before = m.dependency_key(self.root, 'native')
            self.put(name, 'environment change')
            self.assertNotEqual(before, m.dependency_key(self.root, 'native'))

    def test_arm64_keys_and_repositories_are_architecture_isolated(self):
        self.assertNotEqual(m.dependency_key(self.root, 'native'),
                            m.dependency_key(self.root, 'native-arm64'))
        self.assertEqual(m.repository_name('Owner/Repo', 'native-arm64'),
                         'owner/repo/ci-native-arm64-dependencies')

    def test_symlink_dependency_input_is_rejected(self):
        (self.root / 'global.json').unlink()
        (self.root / 'global.json').symlink_to(self.root / 'src/Product.cs')
        with self.assertRaises(ValueError):
            m.dependency_key(self.root, 'native')


class ImageRegistryTests(unittest.TestCase):
    def manifest(self):
        return json.dumps({'schemaVersion': 2, 'mediaType': 'application/vnd.oci.image.manifest.v1+json', 'config': {}}).encode()

    def test_digest_is_computed_from_actual_response_bytes(self):
        raw = self.manifest()
        digest = 'sha256:' + hashlib.sha256(raw).hexdigest()
        registry = m.Registry()
        registry.get = Mock(return_value=(raw, {'Docker-Content-Digest': digest}))
        self.assertEqual(registry.lookup('owner/repo/ci-native-dependencies', KEY), 'ghcr.io/owner/repo/ci-native-dependencies@' + digest)
        registry.get.return_value = (raw, {'Docker-Content-Digest': 'sha256:' + '0' * 64})
        with self.assertRaisesRegex(ValueError, 'digest mismatch'):
            registry.lookup('owner/repo/ci-native-dependencies', KEY)

    def test_arm64_index_requires_arm64_and_rejects_amd64_only(self):
        registry = m.Registry()
        doc = {'schemaVersion': 2, 'mediaType': 'application/vnd.oci.image.index.v1+json',
               'manifests': [{'platform': {'os': 'linux', 'architecture': 'amd64'}}]}
        registry.get = Mock(return_value=(json.dumps(doc).encode(), {}))
        with self.assertRaisesRegex(ValueError, 'linux/arm64'):
            registry.lookup('owner/repo/ci-native-arm64-dependencies', KEY)
        doc['manifests'][0]['platform']['architecture'] = 'arm64'
        registry.get.return_value = (json.dumps(doc).encode(), {})
        self.assertIn('@sha256:', registry.lookup('owner/repo/ci-native-arm64-dependencies', KEY))

    def test_only_missing_tag_is_normal_unavailability(self):
        registry = m.Registry()
        registry.get = Mock(side_effect=HTTPError('url', 404, 'missing', {}, None))
        self.assertIsNone(registry.lookup('owner/repo/ci-native-dependencies', KEY))
        registry.get.side_effect = HTTPError('url', 403, 'denied', {}, None)
        with self.assertRaises(HTTPError):
            registry.lookup('owner/repo/ci-native-dependencies', KEY)

    def test_credentials_are_never_sent_to_unexpected_auth_host(self):
        registry = m.Registry()
        challenge = {'WWW-Authenticate': 'Bearer realm="https://untrusted.example/token",service="ghcr.io"'}
        registry.get = Mock(side_effect=HTTPError('url', 401, 'auth', challenge, None))
        with patch.dict(os.environ, GHCR_USER='owner', GHCR_TOKEN='not-in-output'):
            with self.assertRaisesRegex(ValueError, 'authentication destination'):
                registry.lookup('owner/repo/ci-native-dependencies', KEY)
        self.assertEqual(registry.get.call_count, 1)

    def test_authentication_retries_only_the_expected_registry(self):
        registry = m.Registry()
        challenge = {'WWW-Authenticate': 'Bearer realm="https://ghcr.io/token",service="ghcr.io"'}
        registry.get = Mock(side_effect=[HTTPError('url', 401, 'auth', challenge, None),
                                        (b'{"token":"bearer"}', {}), (self.manifest(), {})])
        with patch.dict(os.environ, GHCR_USER='owner', GHCR_TOKEN='not-in-output'):
            registry.lookup('owner/repo/ci-native-dependencies', KEY)
        self.assertTrue(registry.get.call_args_list[1].args[0].startswith('https://ghcr.io/token?'))
        self.assertEqual(registry.get.call_args_list[2].args[1]['Authorization'], 'Bearer bearer')

    def test_index_must_support_the_declared_platform(self):
        registry = m.Registry()
        data = json.dumps({'schemaVersion': 2, 'mediaType': 'application/vnd.oci.image.index.v1+json', 'manifests': [{'platform': {'os': 'linux', 'architecture': 'arm64'}}]}).encode()
        registry.get = Mock(return_value=(data, {}))
        with self.assertRaisesRegex(ValueError, 'linux/amd64'):
            registry.lookup('owner/repo/ci-native-dependencies', KEY)


class ImageMappingTests(unittest.TestCase):
    @patch.object(m, 'dependency_key', return_value=KEY)
    def test_resolution_snapshots_two_digests(self, key):
        registry = Mock()
        registry.lookup.side_effect = [REF, REF.replace('ci-native', 'ci-browser')]
        result = m.resolve(Path('.'), 'Owner/Repo', registry)
        self.assertTrue(result['available'])
        self.assertIn('@sha256:', result['native'])
        self.assertEqual(registry.lookup.call_count, 2)

    @patch.object(m, 'dependency_key', return_value=KEY)
    def test_partial_publication_uses_explicit_consistent_host_fallback(self, key):
        registry = Mock()
        registry.lookup.side_effect = [REF, None]
        result = m.resolve(Path('.'), 'owner/repo', registry)
        self.assertFalse(result['available'])
        self.assertEqual((result['native'], result['browser']), ('', ''))
        self.assertEqual(result['mode'], 'host-fallback')

    @patch.object(m, 'dependency_key', return_value=KEY)
    def test_auth_failure_is_not_silently_host_fallback(self, key):
        registry = Mock()
        registry.lookup.side_effect = HTTPError('url', 403, 'denied', {}, None)
        with self.assertRaises(HTTPError):
            m.resolve(Path('.'), 'owner/repo', registry)

    @patch.object(m, 'dependency_key', return_value=KEY)
    @patch.object(m.subprocess, 'run')
    def test_existing_key_is_never_retagged_or_pushed(self, run, key):
        registry = Mock()
        registry.lookup.return_value = REF
        with patch.dict(os.environ, GITHUB_REF='refs/heads/main', GITHUB_EVENT_NAME='push'):
            result = m.publish(Path('.'), 'owner/repo', 'native', 'local:image', registry)
        self.assertEqual(result['ref'], REF)
        run.assert_not_called()

    def test_pr_publication_is_rejected(self):
        with patch.dict(os.environ, GITHUB_REF='refs/pull/1/merge', GITHUB_EVENT_NAME='pull_request'):
            with self.assertRaisesRegex(ValueError, 'main-only'):
                m.publish(Path('.'), 'owner/repo', 'native', 'local:image', Mock())

    @patch.object(m, 'dependency_key', return_value=KEY)
    @patch.object(m.subprocess, 'run')
    @patch.object(m.subprocess, 'check_output', return_value='{}')
    def test_mislabeled_image_cannot_be_published(self, output, run, key):
        registry = Mock()
        registry.lookup.return_value = None
        with patch.dict(os.environ, GITHUB_REF='refs/heads/main', GITHUB_EVENT_NAME='workflow_dispatch'):
            with self.assertRaisesRegex(ValueError, 'label'):
                m.publish(Path('.'), 'owner/repo', 'native', 'local:image', registry)
        run.assert_not_called()


if __name__ == '__main__':
    unittest.main()
