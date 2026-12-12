"""Pinned, process-local Lavapipe closure; never install packages or replace libc.

The selected Ubuntu ELF libraries run on glibc 2.39. Package-level dependencies
also cover unrelated drivers, so validate the selected closure in the actual
consumer environment before running tests. No package maintainer scripts run.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import platform
import shutil
import subprocess
import sys
import tarfile
import tempfile
import time
import urllib.request

ROOT = Path(__file__).resolve().parents[2]
LOCK = Path(__file__).with_suffix(".json")
DESTINATION = ROOT / "artifacts/dev-env/gpu-runtime"


def digest(path):
    with path.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def read_lock():
    lock = json.loads(LOCK.read_text())
    names = set()
    for item in lock["packages"]:
        name = item["library"]
        member = PurePosixPath(item["member"])
        if (Path(name).name != name or name in names or
                not name.startswith("lib") or ".so" not in name or
                member.parent != PurePosixPath("usr/lib/x86_64-linux-gnu") or
                not item["url"].startswith("https://archive.ubuntu.com/ubuntu/pool/")):
            raise ValueError("Invalid GPU runtime lock entry")
        names.add(name)
        for field in ("sha256", "librarySha256"):
            value = item[field]
            if len(value) != 64 or any(c not in "0123456789abcdef" for c in value):
                raise ValueError("Invalid SHA256 in GPU runtime lock")
    return lock


def check_files(directory, lock):
    if directory.is_symlink() or (directory / "lib").is_symlink():
        raise ValueError("GPU runtime directories must not be symlinks")
    expected = {item["library"] for item in lock["packages"]}
    if {p.name for p in (directory / "lib").iterdir()} != expected:
        raise ValueError("Unexpected GPU runtime library inventory")
    for item in lock["packages"]:
        path = directory / "lib" / item["library"]
        if path.is_symlink() or not path.is_file() or digest(path) != item["librarySha256"]:
            raise ValueError(f"GPU runtime library failed verification: {path.name}")


def download(item, archive):
    for attempt in range(4):
        try:
            with urllib.request.urlopen(item["url"], timeout=90) as response, archive.open("wb") as output:
                shutil.copyfileobj(response, output)
            if digest(archive) != item["sha256"]:
                raise ValueError(f"Package checksum mismatch: {item['package']}")
            return
        except (OSError, TimeoutError):
            if attempt == 3:
                raise
            time.sleep(2 ** attempt)


def extract_library(archive, item, output):
    # Stream the one allowlisted regular file; never extract tar paths or links.
    process = subprocess.Popen(["dpkg-deb", "--fsys-tarfile", str(archive)], stdout=subprocess.PIPE)
    found = False
    try:
        with tarfile.open(fileobj=process.stdout, mode="r|") as members:
            for member in members:
                if member.name.removeprefix("./") != item["member"]:
                    continue
                if found or not member.isfile():
                    raise ValueError("Expected exactly one regular library file")
                found = True
                with members.extractfile(member) as source, output.open("wb") as target:
                    shutil.copyfileobj(source, target)
        if process.wait() != 0 or not found or digest(output) != item["librarySha256"]:
            raise ValueError(f"Extracted library failed verification: {item['library']}")
    finally:
        if process.poll() is None:
            process.kill()
        process.wait()
        process.stdout.close()


def manifest(lock, destination):
    return {"file_format_version": "1.0.0", "ICD": {
        "api_version": lock["apiVersion"],
        "library_path": str(destination / "lib/libvulkan_lvp.so")}}


def verify(directory, lock):
    check_files(directory, lock)
    path = directory / "lvp.json"
    if path.is_symlink() or json.loads(path.read_text()) != manifest(lock, directory):
        raise ValueError("GPU ICD manifest is stale or modified")
    env = dict(os.environ)
    env["LD_LIBRARY_PATH"] = str(directory / "lib") + ":" + env.get("LD_LIBRARY_PATH", "")
    # Resolve every relocation now: missing dependencies/ABI mismatches are errors,
    # not a reason to fall back to the system ICD or skip GPU tests.
    subprocess.run([sys.executable, "-c",
                    "import ctypes,sys; ctypes.CDLL(sys.argv[1])",
                    str(directory / "lib/libvulkan_lvp.so")], env=env, check=True)


def provision(directory, lock):
    if directory.exists():
        verify(directory, lock)
        return
    directory.parent.mkdir(parents=True, exist_ok=True)
    with tempfile.TemporaryDirectory(prefix="gpu-runtime-", dir=directory.parent) as temp:
        staging = Path(temp) / "runtime"
        (staging / "lib").mkdir(parents=True)
        for item in lock["packages"]:
            archive = Path(temp) / "package.deb"
            download(item, archive)
            extract_library(archive, item, staging / "lib" / item["library"])
        check_files(staging, lock)
        (staging / "lvp.json").write_text(json.dumps(manifest(lock, directory), indent=2) + "\n")
        staging.rename(directory)
    verify(directory, lock)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--verify", action="store_true")
    args = parser.parse_args()
    if platform.system() != "Linux" or platform.machine() != "x86_64":
        parser.error("This pinned GPU runtime is Linux x86_64 only")
    lock = read_lock()
    (verify if args.verify else provision)(DESTINATION, lock)
    print(f"Verified {lock['version']} ({digest(LOCK)})")


if __name__ == "__main__":
    main()
