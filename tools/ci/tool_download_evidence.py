#!/usr/bin/env python3
"""Acquisition-only diagnostic. Never execute any collected download body."""
import argparse
import datetime
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile
import tomllib
from urllib.parse import urlsplit, urlunsplit

BODY_CAP = 20 * 1024 * 1024  # Total retained bodies, not per file.
LOG_CAP = 1024 * 1024
TARGETS = (
    ("http:ninja", "1.13.2", "http-ninja", "ninja-linux.zip"),
    ("http:clang-format", "2026.09.01", "http-clang-format", "clang-format-22_linux-amd64"),
)
SECRET_NAME = re.compile(r"token|secret|password|credential|authorization|cookie|proxy|header", re.I)
URL = re.compile(r"https?://[^\s\"<>]+")
INTERESTING = re.compile(r"GET |Checksum mismatch|Expected:\s+sha|Actual:\s+sha|Version: |http:ninja@|http:clang-format@")


def safe_url(match):
    try:
        value = urlsplit(match.group())
        # Explicitly omit userinfo, query AND fragment (including signed routes).
        return urlunsplit((value.scheme, value.hostname or "", value.path, "", ""))
    except ValueError:
        return "[invalid-url-redacted]"


def sanitize_log(data, environment):
    secrets = sorted({value for name, value in environment.items()
                      if SECRET_NAME.search(name) and len(value) >= 4}, key=len, reverse=True)
    kept = []
    for line in data.decode("utf-8", errors="replace").splitlines():
        line = re.sub(r"\x1b\[[0-9;]*[A-Za-z]", "", line)
        if not INTERESTING.search(line):
            continue
        if re.search(r"authorization|cookie|proxy|header|password|credential|token|secret", line, re.I):
            kept.append("[sensitive diagnostic line omitted]")
            continue
        for value in secrets:
            line = line.replace(value, "[redacted]")
        line = URL.sub(safe_url, line)
        kept.append(line[:2048])
    return "\n".join(kept) + "\n"


def regular_file(path, root):
    """Reject symlink escape, directories, devices, FIFOs and hardlinks."""
    try:
        path.resolve().relative_to(root.resolve())
        if any(part.is_symlink() for part in [path, *path.parents] if part != root.parent):
            return False
        info = path.lstat()
        return stat.S_ISREG(info.st_mode) and info.st_nlink == 1
    except (OSError, ValueError):
        return False


def new_directory(path):
    # Never reuse an existing directory or follow a symlink (including parents).
    if any(parent.is_symlink() for parent in [path, *path.parents]):
        raise ValueError("unsafe evidence directory")
    path.mkdir(mode=0o700, parents=True, exist_ok=False)


def atomic_write(path, data):
    # The containing directory was created exclusively by this invocation.
    if path.exists() or path.is_symlink():
        raise FileExistsError("evidence destination already exists")
    with tempfile.NamedTemporaryFile(prefix=".evidence-", dir=path.parent, delete=False) as stream:
        temporary = Path(stream.name)
        try:
            os.chmod(temporary, 0o600)
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
            os.replace(temporary, path)
        finally:
            temporary.unlink(missing_ok=True)


def write_status_fallback(output, status, log_data, log_truncated, environment):
    # Separate sibling survives main collector parse/IO errors or existing output.
    fallback = output.with_name(output.name + "-status")
    new_directory(fallback)
    sanitized = sanitize_log(log_data, environment).encode("utf-8")
    atomic_write(fallback / "mise-debug.sanitized.log", sanitized[:LOG_CAP])
    report = {"schema": 1, "event": "pre-collection-install-status",
              "install_exit_code": status, "log_truncated": log_truncated,
              "sanitized_log_truncated": len(sanitized) > LOG_CAP,
              "captured_at_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
              "verdict": "status-only-not-proof-of-body-retention"}
    # Status marker last: upload gate never accepts partially written status.
    atomic_write(fallback / "status.json", (json.dumps(report, indent=2) + "\n").encode())


def lock_platform_pin(locked, platform):
    # mise.lock quotes the ENTIRE key; config instead uses nested platform tables.
    flat = locked.get("platforms." + platform)
    nested = locked.get("platforms", {})
    if not isinstance(nested, dict):
        raise ValueError("invalid nested platform table")
    nested = nested.get(platform)
    candidates = [pin for pin in (flat, nested) if pin is not None]
    if not candidates or any(not isinstance(pin, dict) for pin in candidates):
        raise ValueError("missing or invalid lock platform pin")
    if any(pin != candidates[0] for pin in candidates[1:]):
        raise ValueError("conflicting flat and nested lock platform pins")
    pin = candidates[0]
    if not all(isinstance(pin.get(key), str) for key in ("url", "checksum")):
        raise ValueError("incomplete lock platform pin")
    return pin


def collect(repo, root, output, exit_code, version, log_data, log_truncated, environment):
    # A fresh output directory prevents stale or unknown files from being uploaded.
    new_directory(output)
    config = tomllib.loads((repo / "mise.toml").read_text())
    lock = tomllib.loads((repo / "mise.lock").read_text())
    report = {
        "schema": 1, "purpose": "acquisition evidence, NOT product correctness validation",
        "captured_at_utc": datetime.datetime.now(datetime.timezone.utc).isoformat(),
        "mise_version": version.strip()[:256], "install_exit_code": exit_code,
        "log_truncated": log_truncated, "response_headers_available": False,
        "configuration_sha256": {name: hashlib.sha256((repo / name).read_bytes()).hexdigest()
                                 for name in ("mise.toml", "mise.lock", "tools/setup/mise-bootstrap.json")},
        "routing_environment_names_only": sorted(name for name in environment
                                                 if re.search("proxy|header", name, re.I)),
        "targets": [],
    }
    validated = []
    for tool, version, folder, filename in TARGETS:
        pin = config["tools"][tool]["platforms"]["linux-x64"]
        versions = [item for item in lock["tools"][tool] if item["version"] == version]
        if len(versions) != 1:
            raise ValueError("missing or ambiguous locked tool version")
        lock_pin = lock_platform_pin(versions[0], "linux-x64")
        if any(pin[key] != lock_pin[key] for key in ("url", "checksum")):
            raise ValueError("diagnostic config/lock pins differ")
        validated.append((tool, version, folder, filename, pin))
    # Validate BOTH targets before copying any body; never emit partial pin claims.
    remaining = BODY_CAP
    for tool, version, folder, filename, pin in validated:
        relative = Path("data/downloads") / folder / version / filename
        path = root / relative
        item = {"tool": tool, "version": version, "path_relative_to_owned_root": relative.as_posix(),
                "url": pin["url"], "expected_checksum": pin["checksum"],
                "config_lock_pin_equal": True}
        if not regular_file(path, root):
            item["classification"] = "missing-or-unsafe-file"
            report["targets"].append(item)
            continue
        digest = hashlib.sha256()
        retained = 0
        size = 0
        magic = b""
        # At most BODY_CAP bytes are copied; full size/hash still describe the source.
        destination = output / (folder + ".body.inert")
        with path.open("rb") as source, destination.open("xb") as target:
            os.chmod(destination, 0o600)
            while chunk := source.read(64 * 1024):
                if not magic:
                    magic = chunk[:16]
                digest.update(chunk)
                size += len(chunk)
                part = chunk[:remaining]
                target.write(part)
                retained += len(part)
                remaining -= len(part)
        checksum = "sha256:" + digest.hexdigest()
        item.update(size_bytes=size, sha256=digest.hexdigest(), magic_hex=magic.hex(),
                    format=("ELF" if magic.startswith(b"\x7fELF") else "ZIP" if magic.startswith(b"PK\x03\x04")
                            else "gzip" if magic.startswith(b"\x1f\x8b") else "other"),
                    retained_bytes=retained, truncated=retained != size,
                    retained_file=destination.name,
                    classification="success-control" if checksum == pin["checksum"] else "checksum-mismatch")
        report["targets"].append(item)
    report["verdict"] = ("mismatching-bytes-retained" if any(item["classification"] == "checksum-mismatch"
                         for item in report["targets"]) else "inconclusive-no-target-mismatch-observed")
    sanitized = sanitize_log(log_data, environment).encode("utf-8")
    report["sanitized_log_truncated"] = len(sanitized) > LOG_CAP
    atomic_write(output / "mise-debug.sanitized.log", sanitized[:LOG_CAP])
    atomic_write(output / "manifest.json", (json.dumps(report, indent=2) + "\n").encode())
    return report


def run(mise, repo, root, output, environment):
    """Run only locked acquisition; preserve its status even if collection fails."""
    version = subprocess.run([str(mise), "--version"], env=environment, cwd=repo,
                             capture_output=True, text=True, check=True).stdout
    child = subprocess.Popen([str(mise), "install", "--locked"], cwd=repo, env=environment,
                             stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
    log_data = bytearray()
    total = 0
    while chunk := child.stdout.read(65536):
        total += len(chunk)
        log_data.extend(chunk[:max(0, LOG_CAP - len(log_data))])
    status = child.wait()
    # Shell-compatible signal status; original nonzero codes (e.g. 1/100) remain exact.
    status = status if status >= 0 else 128 - status
    print(json.dumps({"event": "mise-install-exit", "install_exit_code": status}), flush=True)
    fallback_failed = False
    try:
        write_status_fallback(output, status, bytes(log_data), total > LOG_CAP, environment)
    except Exception as error:
        fallback_failed = True
        print("Status fallback failed (" + type(error).__name__ + ")", file=sys.stderr)
    try:
        report = collect(repo, root, output, status, version, bytes(log_data), total > LOG_CAP, environment)
        print("Tool download diagnostic: " + report["verdict"])
    except Exception as error:
        # No exception text: filesystem/child exceptions can contain sensitive paths.
        print("Evidence collection failed (" + type(error).__name__ + ")", file=sys.stderr)
        return status or 1
    return status or (1 if fallback_failed else 0)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--mise", type=Path, required=True)
    parser.add_argument("--repo", type=Path, required=True)
    parser.add_argument("--root", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    args = parser.parse_args()
    return run(args.mise.resolve(), args.repo.resolve(), args.root.resolve(), args.output.absolute(), dict(os.environ))


if __name__ == "__main__":
    sys.exit(main())
