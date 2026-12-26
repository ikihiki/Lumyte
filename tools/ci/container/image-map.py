#!/usr/bin/env python3
"""GHCR dependency-key tags -> one immutable digest snapshot per CI run.
404 means explicit host fallback. Authentication/network/integrity failures do not.
Only the main publisher may create a key tag; an existing key is never overwritten.
"""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import time
import urllib.error
import urllib.parse
import urllib.request

ROOT = Path(__file__).resolve().parents[3]
PROFILES = ('native', 'browser')
HELPERS = {'Dependencies.Dockerfile', 'build-dependencies.sh', 'install-browser.sh',
           'chrome.json', 'nuget-base.py', 'cargo-prebuilt.py', 'precompile-cargo.py',
           'prepare-precompiled.sh', 'image-policy.json', 'prefetch-nuget.py'}
ACCEPT = ', '.join(('application/vnd.oci.image.index.v1+json',
                    'application/vnd.oci.image.manifest.v1+json',
                    'application/vnd.docker.distribution.manifest.list.v2+json',
                    'application/vnd.docker.distribution.manifest.v2+json'))


def is_input(name):
    p = Path(name)
    # NuGet versions are a repository-wide contract, not project/build metadata.
    return (name in {'global.json', 'mise.toml', 'mise.lock', 'NuGet.config', 'Directory.Packages.props',
                     'build/Build.Prefetch.cs', 'build/Build.Tools.cs', 'build/Build.Environment.cs',
                     'build/Build.Dxc.cs', 'build/Build.RustTools.cs', 'build/NativeToolResolver.cs',
                     'build/PythonRuntimes.json', 'build/RustBootstrap.json', 'build/packages.lock.json'}
            or (name.startswith('build/') and p.name.endswith('ToolchainAdapter.cs'))
            or (name.startswith('modules/build/src/') and p.suffix in {'.cs', '.csproj', '.props', '.targets'})
            or name.startswith('.mise/locks/')
            or p.name in {'Cargo.toml', 'Cargo.lock'}
            or (name.startswith('tools/setup/') and p.suffix in {'.sh', '.ps1', '.json', '.cmake'})
            or (name.startswith('native/') and p.suffix in {'.py', '.json', '.h', '.targets', '.proj'})
            or (name.startswith('src/') and p.name in {'Native.Build.targets', 'Native.proj'})
            or (name.startswith('tools/ci/container/') and p.name in HELPERS))


def dependency_key(root, profile):
    policy = json.loads((root / 'tools/ci/container/image-policy.json').read_text())
    if policy.get('schema') != 1 or type(policy.get('epoch')) is not int or policy['epoch'] < 1 or policy.get('platform') != 'linux/amd64':
        raise ValueError('Unsupported image policy')
    names = subprocess.check_output(['git', '-C', str(root), 'ls-files', '-z']).decode().split('\0')
    inputs = []
    for name in sorted(filter(is_input, filter(None, names))):
        path = root / name
        if path.is_symlink() or not path.is_file():
            raise ValueError('Missing/linked image input: ' + name)
        inputs.append([name, hashlib.sha256(path.read_bytes()).hexdigest(), path.stat().st_mode & 0o111])
    if not inputs:
        raise ValueError('Empty dependency input set')
    data = json.dumps({'schema': 1, 'profile': profile, 'policy': {**policy, 'platform': 'linux/arm64'} if profile == 'native-arm64' else policy, 'inputs': inputs}, sort_keys=True, separators=(',', ':')).encode()
    return 'deps-v1-' + hashlib.sha256(data).hexdigest()


class NoRedirect(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        raise ValueError('Registry redirect refused; credentials were not forwarded')


class Registry:
    def __init__(self):
        self.opener = urllib.request.build_opener(NoRedirect())

    def get(self, url, headers):
        for attempt in range(3):
            try:
                with self.opener.open(urllib.request.Request(url, headers=headers), timeout=30) as response:
                    data = response.read(1024 * 1024 + 1)
                    if len(data) > 1024 * 1024:
                        raise ValueError('Oversized registry response')
                    return data, response.headers
            except urllib.error.HTTPError as error:
                if error.code not in (429, 500, 502, 503, 504) or attempt == 2:
                    raise
            except (urllib.error.URLError, TimeoutError):
                if attempt == 2:
                    raise
            time.sleep(2 ** attempt)

    def lookup(self, repository, key):
        if not re.fullmatch(r'[a-z0-9_.-]+/[a-z0-9_.-]+/ci-(?:native|browser|gpu|native-arm64)-dependencies', repository):
            raise ValueError('Unexpected GHCR repository')
        if not re.fullmatch(r'deps-v1-[a-f0-9]{64}', key):
            raise ValueError('Invalid dependency key')
        url = f'https://ghcr.io/v2/{repository}/manifests/{key}'
        headers = {'Accept': ACCEPT}
        try:
            data, response = self.get(url, headers)
        except urllib.error.HTTPError as error:
            if error.code == 404:
                return None
            if error.code != 401:
                raise
            challenge = error.headers.get('WWW-Authenticate', '')
            fields = dict(re.findall(r'(\w+)="([^"]*)"', challenge))
            if fields.get('realm') != 'https://ghcr.io/token' or fields.get('service') != 'ghcr.io':
                raise ValueError('Unexpected registry authentication destination')
            token_headers = {}
            user, secret = os.environ.get('GHCR_USER'), os.environ.get('GHCR_TOKEN')
            if user and secret:
                token_headers['Authorization'] = 'Basic ' + base64.b64encode((user + ':' + secret).encode()).decode()
            token_url = 'https://ghcr.io/token?' + urllib.parse.urlencode({'service': 'ghcr.io', 'scope': f'repository:{repository}:pull'})
            raw, _ = self.get(token_url, token_headers)
            token = json.loads(raw).get('token') or json.loads(raw).get('access_token')
            if not isinstance(token, str) or not token:
                raise ValueError('Registry did not issue a pull token')
            headers['Authorization'] = 'Bearer ' + token
            try:
                data, response = self.get(url, headers)
            except urllib.error.HTTPError as error:
                if error.code == 404:
                    return None
                raise
        digest = 'sha256:' + hashlib.sha256(data).hexdigest()
        reported = response.get('Docker-Content-Digest')
        if reported and reported != digest:
            raise ValueError('Registry manifest digest mismatch')
        manifest = json.loads(data)
        if manifest.get('schemaVersion') != 2 or manifest.get('mediaType') not in ACCEPT.split(', '):
            raise ValueError('Unsupported image manifest')
        architecture = 'arm64' if '/ci-native-arm64-dependencies' in repository else 'amd64'
        if 'manifests' in manifest and not any(item.get('platform', {}).get('os') == 'linux' and item.get('platform', {}).get('architecture') == architecture for item in manifest['manifests']):
            raise ValueError('Image index does not contain linux/' + architecture)
        return 'ghcr.io/' + repository + '@' + digest


def repository_name(repository, profile):
    value = repository.lower()
    if not re.fullmatch(r'[a-z0-9_.-]+/[a-z0-9_.-]+', value):
        raise ValueError('Expected owner/repository')
    return value + '/ci-' + profile + '-dependencies'


def resolve(root, repository, registry):
    result = {'keys': {}, 'native': '', 'browser': '', 'available': False, 'mode': 'host-fallback'}
    found = {}
    for profile in PROFILES:
        key = dependency_key(root, profile)
        result['keys'][profile] = key
        found[profile] = registry.lookup(repository_name(repository, profile), key)
    if all(found.values()):
        result.update(found, available=True, mode='dependency-images')
    else:
        result['reason'] = 'Dependency-key images are not yet published; using explicit host setup for this run.'
    return result


def publish(root, repository, profile, image, registry):
    if os.environ.get('GITHUB_REF') != 'refs/heads/main' or os.environ.get('GITHUB_EVENT_NAME') == 'pull_request':
        raise ValueError('Dependency-key publication is main-only')
    key = dependency_key(root, profile)
    repo = repository_name(repository, profile)
    existing = registry.lookup(repo, key)
    if existing:
        return {'profile': profile, 'key': key, 'ref': existing, 'publication': 'reused; tag not overwritten'}
    labels = json.loads(subprocess.check_output(['docker', 'image', 'inspect', image, '--format', '{{json .Config.Labels}}'], text=True))
    if labels.get('dev.lumyte.dependency-key') != key:
        raise ValueError('Built image dependency-key label does not match publication key')
    tag = 'ghcr.io/' + repo + ':' + key
    subprocess.run(['docker', 'tag', image, tag], check=True)
    subprocess.run(['docker', 'push', tag], check=True)
    ref = registry.lookup(repo, key)
    if not ref:
        raise ValueError('Published image could not be resolved')
    return {'profile': profile, 'key': key, 'ref': ref, 'publication': 'created'}


def emit(result):
    print(json.dumps(result, indent=2))
    if os.environ.get('GITHUB_OUTPUT'):
        with open(os.environ['GITHUB_OUTPUT'], 'a') as stream:
            for name in ('native', 'browser', 'ref', 'key'):
                if name in result:
                    stream.write(name + '=' + result[name] + '\n')
            if 'exists' in result:
                stream.write('exists=' + str(result['exists']).lower() + '\n')
            if 'available' in result:
                stream.write('available=' + str(result['available']).lower() + '\n')
    if os.environ.get('GITHUB_STEP_SUMMARY'):
        with open(os.environ['GITHUB_STEP_SUMMARY'], 'a') as stream:
            stream.write('## Dependency image selection\n```json\n' + json.dumps(result, indent=2) + '\n```\n')


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('action', choices=('key', 'lookup', 'resolve', 'resolve-arm64', 'publish'))
    parser.add_argument('--root', type=Path, default=ROOT)
    parser.add_argument('--repository', default=os.environ.get('GITHUB_REPOSITORY', 'ikihiki/Lumyte'))
    parser.add_argument('--profile', choices=(*PROFILES, 'gpu', 'native-arm64'), default='native')
    parser.add_argument('--local-image')
    args = parser.parse_args()
    if args.action == 'key':
        print(dependency_key(args.root, args.profile))
    elif args.action == 'lookup':
        key = dependency_key(args.root, args.profile)
        ref = Registry().lookup(repository_name(args.repository, args.profile), key)
        emit({'key': key, 'ref': ref or '', 'exists': ref is not None})
    elif args.action == 'resolve-arm64':
        key = dependency_key(args.root, 'native-arm64')
        ref = Registry().lookup(repository_name(args.repository, 'native-arm64'), key)
        emit({'key': key, 'native': ref or '', 'available': ref is not None,
              'mode': 'dependency-images' if ref else 'host-fallback'})
    elif args.action == 'resolve':
        emit(resolve(args.root, args.repository, Registry()))
    else:
        if not args.local_image:
            parser.error('--local-image is required for publish')
        emit(publish(args.root, args.repository, args.profile, args.local_image, Registry()))


if __name__ == '__main__':
    main()
