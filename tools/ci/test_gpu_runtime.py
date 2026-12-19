"""The software GPU override is verified, isolated, and cannot change host ABI."""
import hashlib
import importlib.util
import json
from pathlib import Path
import subprocess
import tempfile
import unittest
from unittest.mock import patch

import yaml

SPEC = importlib.util.spec_from_file_location("gpu_runtime", Path(__file__).with_name("gpu-runtime.py"))
RUNTIME = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(RUNTIME)


class GpuRuntimeTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        (self.root / "lib").mkdir()
        self.payload = b"verified fixture library"
        (self.root / "lib/libfixture.so").write_bytes(self.payload)
        self.item = dict(library="libfixture.so", member="usr/lib/x86_64-linux-gnu/libfixture.so",
                         librarySha256=hashlib.sha256(self.payload).hexdigest())
        self.lock = dict(apiVersion="1.4.354", packages=[self.item])

    def test_inventory_accepts_only_exact_verified_regular_files(self):
        RUNTIME.check_files(self.root, self.lock)

    def test_changed_binary_is_rejected(self):
        (self.root / "lib/libfixture.so").write_bytes(b"corrupt")
        with self.assertRaises(ValueError):
            RUNTIME.check_files(self.root, self.lock)

    def test_extra_library_is_rejected(self):
        (self.root / "lib/libc.so.6").write_bytes(b"must not override libc")
        with self.assertRaises(ValueError):
            RUNTIME.check_files(self.root, self.lock)

    def test_symlink_is_rejected_even_if_target_hash_matches(self):
        path = self.root / "lib/libfixture.so"
        path.rename(self.root / "original")
        path.symlink_to(self.root / "original")
        with self.assertRaises(ValueError):
            RUNTIME.check_files(self.root, self.lock)

    def test_cached_manifest_cannot_select_system_driver(self):
        (self.root / "lvp.json").write_text(json.dumps({"ICD": {"library_path": "/usr/lib/wrong.so"}}))
        with self.assertRaises(ValueError):
            RUNTIME.verify(self.root, self.lock)

    def test_cached_closure_must_load_without_abi_errors(self):
        (self.root / "lvp.json").write_text(json.dumps(RUNTIME.manifest(self.lock, self.root)))
        with patch.object(RUNTIME.subprocess, "run", side_effect=subprocess.CalledProcessError(1, "loader")):
            with self.assertRaises(subprocess.CalledProcessError):
                RUNTIME.verify(self.root, self.lock)

    def test_lock_is_libraries_only_no_loader_or_libc(self):
        lock = RUNTIME.read_lock()
        names = {p["library"] for p in lock["packages"]}
        self.assertEqual(len(names), 8)
        self.assertNotIn("libc.so.6", names)
        self.assertFalse(any(n.startswith("ld-") for n in names))

    def test_stream_extract_reads_only_allowlisted_member(self):
        package = self.root / "package"
        (package / "DEBIAN").mkdir(parents=True)
        (package / "DEBIAN/control").write_text(
            "Package: fixture\nVersion: 1\nArchitecture: amd64\nMaintainer: Test <test@example.invalid>\nDescription: fixture\n")
        member = package / self.item["member"]
        member.parent.mkdir(parents=True)
        member.write_bytes(self.payload)
        (member.parent / "libunwanted.so").write_bytes(b"not copied")
        archive = self.root / "fixture.deb"
        subprocess.run(["dpkg-deb", "--build", str(package), str(archive)], check=True, stdout=subprocess.DEVNULL)
        output = self.root / "extracted.so"
        RUNTIME.extract_library(archive, self.item, output)
        self.assertEqual(output.read_bytes(), self.payload)
        self.assertFalse((self.root / "libunwanted.so").exists())

    def test_shader_cache_reuses_only_matching_driver_and_backend(self):
        jobs = yaml.safe_load((RUNTIME.ROOT / '.github/workflows/composition.yml').read_text())['jobs']
        steps = jobs['gpu-linux-x64']['steps']
        cache = next(step for step in steps if step.get('name') == 'Cache ordinary GPU compiled shaders')['with']
        prefix = cache['restore-keys'].strip()
        self.assertEqual(len(cache['restore-keys'].splitlines()), 1)
        self.assertEqual(cache['key'], prefix + '${{ steps.gpu-cache.outputs.source }}')
        for identity in ('runner.arch', 'steps.gpu-cache.outputs.driver', 'steps.gpu-cache.outputs.packages', 'matrix.backend'):
            self.assertIn('${{ ' + identity + ' }}', prefix)
        self.assertEqual(cache['path'], 'artifacts/dev-env/mesa-cache')
        cold = next(step for step in steps if step.get('name') == 'Native / cold-cache maximum drawing program')
        self.assertEqual(cold['if'], "matrix.backend == 'Vulkan'")
        self.assertIn('mktemp -d', cold['run'])
        self.assertIn('export MESA_SHADER_CACHE_DIR=', cold['run'])
        self.assertLess(steps.index(cold), next(i for i, step in enumerate(steps) if step.get('name') == 'Cache ordinary GPU compiled shaders'))

    def test_ci_cache_experiment_is_local_and_preserves_contracts(self):
        workflow = yaml.safe_load((RUNTIME.ROOT / '.github/workflows/composition.yml').read_text())
        steps = workflow['jobs']['gpu-linux-x64']['steps']
        cache = next(s for s in steps if s.get('name') == 'Cache ordinary GPU compiled shaders')
        self.assertEqual(cache['if'], "matrix.backend != 'Wgpu'")
        experiment = next(s for s in steps if s.get('name') == 'Measure Wgpu cold and warm shaders on the same runner')
        self.assertEqual(experiment['if'], "matrix.backend == 'Wgpu'")
        self.assertIn('cold1 warm1 warm2 cold2', experiment['run'])
        self.assertEqual(experiment['run'].count('mktemp -d'), 2)
        self.assertIn('--logger:trx', experiment['run'])
        self.assertIn('lscpu', experiment['run'])

    def test_workflow_overrides_only_gpu_lane_after_extract(self):
        workflow = (RUNTIME.ROOT / ".github/workflows/composition.yml").read_text()
        before, remaining = workflow.split("  gpu-linux-x64:\n", 1)
        gpu, after = remaining.split("  quality-linux-x64:\n", 1)
        provision = gpu.index("python3 tools/ci/gpu-runtime.py")
        extract = gpu.index('tar -xzf "$archive"')
        self.assertGreater(provision, extract)
        self.assertEqual(gpu.count("source tools/ci/activate-gpu-runtime.sh"), 4)
        self.assertNotIn("activate-gpu-runtime.sh", before + after)


if __name__ == "__main__":
    unittest.main()
