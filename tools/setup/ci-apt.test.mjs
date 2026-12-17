import assert from 'node:assert/strict';
import { mkdtempSync, readFileSync, readdirSync, rmSync, mkdirSync, writeFileSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { spawnSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import test from 'node:test';

const helper = fileURLToPath(new URL('./ci-apt.sh', import.meta.url));
function run(overrides, arch = 'x86_64') {
  const root = mkdtempSync(join(tmpdir(), 'lumyte-ci-apt-'));
  try {
    const result = spawnSync('bash', ['-eu', '-c',
      'uname() { echo "$TEST_ARCH"; }; source "$TEST_HELPER"; declare -p lumyte_apt_options'], {
      encoding: 'utf8',
      env: { ...process.env, LUMYTE_ENV_ROOT: root, TEST_HELPER: helper,
        TEST_ARCH: arch, LUMYTE_CI_APT: '1', GITHUB_ACTIONS: 'true',
        RUNNER_ENVIRONMENT: 'github-hosted', ID: 'ubuntu', VERSION_CODENAME: 'noble', ...overrides },
    });
    return { ...result, files: readdirSync(root), sources: result.status === 0 &&
      readdirSync(root).length ? readFileSync(join(root, 'ci-apt/sources.list'), 'utf8') : '' };
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
}

test('local setup retains host sources and does not create private configuration', () => {
  const result = run({ LUMYTE_CI_APT: '0', GITHUB_ACTIONS: '' });
  assert.equal(result.status, 0, result.stderr);
  assert.deepEqual(result.files, []);
  assert.ok(result.stdout.includes('lumyte_apt_options=()'));
});
for (const [arch, mirror] of [['x86_64', 'https://archive.ubuntu.com/ubuntu'],
  ['aarch64', 'https://ports.ubuntu.com/ubuntu-ports']]) {
  test('CI ' + arch + ' uses signed official HTTPS indexes and verified archive reuse', () => {
    const result = run({}, arch);
    assert.equal(result.status, 0, result.stderr);
    assert.ok(result.sources.includes(mirror));
    assert.equal(result.sources.trim().split(String.fromCharCode(10)).length, 3);
    assert.ok(result.sources.includes('signed-by=/usr/share/keyrings/ubuntu-archive-keyring.gpg'));
    assert.ok(result.sources.includes('noble-security'));
    assert.ok(result.stdout.includes('Dir::Etc::sourceparts=-'));
    assert.ok(result.stdout.includes('Dir::Cache::archives='));
    assert.ok(result.stdout.includes('Keep-Downloaded-Packages=true'));
    assert.ok(!result.sources.includes('trusted=yes'));
    assert.deepEqual(result.files, ['ci-apt']);
  });
}
for (const overrides of [{ GITHUB_ACTIONS: '' }, { RUNNER_ENVIRONMENT: 'self-hosted' }, { ID: 'debian' },
  { VERSION_CODENAME: 'other' }]) {
  test('CI routing fails closed outside its declared runner: ' + JSON.stringify(overrides), () => {
    const result = run(overrides);
    assert.notEqual(result.status, 0);
    assert.deepEqual(result.files, []);
  });
}
test('CI routing rejects unsupported architectures before writing files', () => {
  const result = run({}, 'unknown');
  assert.notEqual(result.status, 0);
  assert.deepEqual(result.files, []);
});

for (const scenario of ['update-once', 'install-once', 'always-fail']) {
  test('APT retries refresh signed indexes: ' + scenario, () => {
    const result = spawnSync('bash', ['-eu', '-c', `
      source "$TEST_HELPER"
      updates=0; installs=0
      sleep() { :; }
      fake() {
        if [[ "$*" == *" update "* ]]; then
          updates=$((updates+1))
          if [[ "$SCENARIO" == always-fail || ("$SCENARIO" == update-once && "$updates" == 1) ]]; then return 100; fi
        else
          installs=$((installs+1))
          if [[ "$SCENARIO" == install-once && "$installs" == 1 ]]; then return 100; fi
        fi
      }
      status=0
      lumyte_apt_install fake -- test-package || status=$?
      echo "$updates $installs $status"
    `], { encoding: 'utf8', env: { ...process.env, TEST_HELPER: helper,
      LUMYTE_CI_APT: '0', SCENARIO: scenario } });
    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout.trim(), {
      'update-once': '2 1 0', 'install-once': '2 2 0', 'always-fail': '3 0 100',
    }[scenario]);
  });
}

test('x64 security pocket uses the same official signed archive origin', () => {
  const result = run({}, 'x86_64');
  assert.equal(result.status, 0, result.stderr);
  const security = result.sources.trim().split('\n').find(line => line.includes('noble-security'));
  assert.ok(security.includes('https://archive.ubuntu.com/ubuntu'));
  assert.ok(security.includes('signed-by=/usr/share/keyrings/ubuntu-archive-keyring.gpg'));
  assert.ok(!security.includes('security.ubuntu.com'));
});

test('image source normalization preserves suites, signing and unrelated origins', () => {
  const root = mkdtempSync(join(tmpdir(), 'lumyte-image-apt-'));
  try {
    mkdirSync(join(root, 'sources.list.d'));
    const source = join(root, 'sources.list.d/ubuntu.sources');
    writeFileSync(source, 'URIs: http://security.ubuntu.com/ubuntu\nSuites: noble-security\nSigned-By: /usr/share/keyrings/ubuntu-archive-keyring.gpg\n');
    const thirdParty = join(root, 'sources.list.d/other.list');
    const unrelated = 'deb https://packages.microsoft.com/ubuntu/24.04/prod noble main\n';
    writeFileSync(thirdParty, unrelated);
    const docker = readFileSync(new URL('../ci/container/Dependencies.Dockerfile', import.meta.url), 'utf8');
    const start = docker.indexOf('RUN for source ') + 4;
    const end = docker.indexOf('    && LUMYTE_SETUP_TOOLS_ONLY', start);
    assert.ok(start > 3 && end > start);
    const script = docker.slice(start, end).replaceAll('/etc/apt', root).replace(/\\\n/g, '');
    const result = spawnSync('bash', ['-eu', '-c', script], {encoding:'utf8'});
    assert.equal(result.status, 0, result.stderr);
    assert.equal(readFileSync(source, 'utf8'), 'URIs: https://archive.ubuntu.com/ubuntu\nSuites: noble-security\nSigned-By: /usr/share/keyrings/ubuntu-archive-keyring.gpg\n');
    assert.equal(readFileSync(thirdParty, 'utf8'), unrelated);
  } finally {
    rmSync(root, { recursive: true, force: true });
  }
});
