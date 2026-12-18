"""Exercise the actual CPU extraction step against complete and corrupt artifacts."""
import hashlib
import io
import os
from pathlib import Path
import subprocess
import tarfile
import tempfile
import unittest

import yaml

ROOT = Path(__file__).resolve().parents[2]


class CpuArtifactTests(unittest.TestCase):
    def setUp(self):
        self.scratch = tempfile.TemporaryDirectory(prefix='lumyte-cpu-archive-test-')
        self.addCleanup(self.scratch.cleanup)
        self.root = Path(self.scratch.name)
        self.prebuilt = self.root / 'runner/prebuilt'
        self.prebuilt.mkdir(parents=True)
        self.archive = self.prebuilt / 'test-Cpu-linux-x64.tar.gz'
        self.checksum = self.prebuilt / (self.archive.name + '.sha256')
        self.jobs = yaml.safe_load((ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        job = self.jobs['cpu-linux-x64']
        self.script = next(s['run'] for s in job['steps'] if s.get('name') == 'Extract published Cpu tests')
        wrapper = self.root / 'tools/ci/container/exec-image.sh'
        wrapper.parent.mkdir(parents=True)
        wrapper.write_text('#!/usr/bin/env bash\nset -euo pipefail\nshift\nexec "$@"\n')
        with tarfile.open(self.archive, 'w:gz') as archive:
            content = b'Lumyte.Test.Tests\n'
            entry = tarfile.TarInfo('Cpu/projects.txt')
            entry.size = len(content)
            archive.addfile(entry, io.BytesIO(content))
        self.write_checksum()

    def write_checksum(self):
        self.checksum.write_text(hashlib.sha256(self.archive.read_bytes()).hexdigest() + '  ' + self.archive.name + '\n')

    def extract(self):
        env = os.environ.copy()
        env['RUNNER_TEMP'] = str(self.prebuilt.parent)
        return subprocess.run(['bash', '-eo', 'pipefail', '-c', self.script], cwd=self.root, env=env,
                              text=True, capture_output=True)

    def assert_not_extracted(self):
        self.assertFalse((self.root / 'artifacts/test-publish/Cpu/projects.txt').exists())

    def test_valid_archive_extracts(self):
        result = self.extract()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual((self.root / 'artifacts/test-publish/Cpu/projects.txt').read_text(), 'Lumyte.Test.Tests\n')

    def test_truncated_download_fails_before_extraction(self):
        self.archive.write_bytes(self.archive.read_bytes()[:-8])
        result = self.extract()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('FAILED', result.stdout)
        self.assert_not_extracted()

    def test_incomplete_gzip_with_matching_hash_still_fails_before_extraction(self):
        self.archive.write_bytes(self.archive.read_bytes()[:-8])
        self.write_checksum()
        result = self.extract()
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('unexpected end of file', result.stderr)
        self.assert_not_extracted()

    def test_missing_checksum_never_falls_back_to_unverified_extraction(self):
        self.checksum.unlink()
        self.assertNotEqual(self.extract().returncode, 0)
        self.assert_not_extracted()

    def test_producer_validates_before_atomic_publication_and_uploads_checksum(self):
        steps = self.jobs['native-build-linux-x64']['steps']
        script = next(s['run'] for s in steps if s.get('name') == 'Publish Cpu test category')
        self.assertLess(script.index('gzip -t'), script.index('mv --'))
        self.assertLess(script.index('mv --'), script.index('sha256sum'))
        upload = next(s for s in steps if s.get('with', {}).get('name') == 'tests-Cpu-linux-x64')
        self.assertIn('test-Cpu-linux-x64.tar.gz.sha256', upload['with']['path'])
        download = next(s for s in self.jobs['cpu-linux-x64']['steps'] if s.get('with', {}).get('name') == 'tests-Cpu-linux-x64')
        self.assertEqual(download['uses'], 'actions/download-artifact@9000827ccba6bdab643e8b6fd33ac0654aef8333')
        self.assertEqual(download['with']['digest-mismatch'], 'error')


if __name__ == '__main__':
    unittest.main()
