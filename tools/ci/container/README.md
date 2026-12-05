# CI runtime container experiment

This is an experiment, not a production CI migration. It compares the existing
`install-ci-runtime.sh native` step on a fresh SDK container with a prepared image
containing the same runtime packages. Both arms execute the same prebuilt Memory
test assembly with `--no-build --no-restore` and product compilation prohibited.
The producer uses one source snapshot and one NuGet/workspace path for both arms.

```bash
python3 tools/ci/container/benchmark.py --output /absolute/path/to/new-results
```

Requires Docker, Python 3, Git, and tar. It creates a unique local image and retains
logs, source snapshot, build outputs, and test results under the output directory.
It does not push images or prune shared Docker state. The source snapshot is
`git archive HEAD`; commit changes before measuring them.

Three paired samples alternate order. Per-job timings include container startup,
runtime provisioning (baseline only), and tests; base pull, image build and producer
build are timed separately. Dockerfile builds use the resolved base image digest.
The SDK base tag must resolve to the exact SDK pinned by `global.json`.

## Interpretation

- Both measured images are already present locally. The initial base pull is
  reported, but a cold pull of a published custom image is **not measured**.
- Baseline includes runtime APT preparation, **not** the entire current mise setup.
- Memory tests validate a small real product subset, not the complete CPU lane.
- No GPU, browser, AOT, Windows, or alternate-architecture claim is made.
- Image build is a separate maintenance cost; building it for every production
  job would defeat the purpose. A future production rollout needs an independently
  published, digest-pinned image and an end-to-end fresh-runner comparison.
- Keep production jobs unchanged until cold image download plus container startup
  and verification are cheaper than the setup removed, with all lane tests passing.

The advisory `CI runtime container experiment` workflow runs this experiment on
Ubuntu GitHub-hosted runners for PRs changing these files, and can be run manually
once available on the default branch. It does not publish to a registry.

## Main-based native dependency image

`Dependencies.Dockerfile` extends the experiment with native dependencies from an
exact `origin/main` snapshot. Fetch main first, then use an owned archive context:

```bash
git fetch origin main
bash tools/ci/container/build-dependencies.sh lumyte-ci-dependencies:validated
bash tools/ci/container/smoke-dependencies.sh lumyte-ci-dependencies:validated /absolute/new/evidence
```

The image installs signed Ubuntu packages and checksum-pinned mise tools, restores
the host solution's NuGet packages, and runs `cargo fetch --locked` for native
manifests using the repository's pinned native Rust toolchain. `Setup --setup-tool
packages --host-only` is the restore/fetch-only build entry point. It builds the
build runner itself, never the product. Main's product sources and `bin/obj` are
not copied into the final image. SDK files installed by mise are replaced with a
link to the same pinned SDK already supplied by the official base image.

The build helper overlays only the new prefetch helpers until they exist on main;
`/opt/lumyte/main-commit` and `/opt/lumyte/prefetch-inputs.json` record main and the
hashes of the helper files. Base images resolve to an immutable digest at build
time. Consumers must also pin the resulting published image by digest, not a tag.

The native image includes OS runtime/development packages, .NET, Node, mise's
CMake/Ninja/Slang/formatting tools, NuGet packages, native Rust and Cargo crates.
It does not prepare wasm-tools/nightly Rust, browser binaries, Python Playwright,
DXC/vcpkg build assets, or AOT-specific RID packages. Those need separate image
profiles and validation rather than making every CPU job pull a browser image.
New PR dependencies are acquired through ordinary restore/fetch into the same
writable package roots; cache hits are reused without treating the main snapshot
as a dependency lock for the PR. New tool versions still require their setup.

### Avoid duplicate NuGet transport

The image records every baseline NuGet file's bytes, mode and SHA-256 in
`/opt/lumyte/nuget-base.json`. A producer using this image can create a delta:

```bash
python3 tools/ci/prebuilt.py create "$ARCHIVE" --rid linux-x64 \
  --configuration Release --sdk 10.0.403 --nuget-root "$NUGET_PACKAGES" \
  --nuget-base-manifest /opt/lumyte/nuget-base.json
```

Only exactly matching baseline NuGet files are omitted; added or changed PR files
remain in the archive. The artifact retains the complete dependency manifest.
Consumers on the same image use normal `extract`/`verify` with the same absolute
NuGet root: every omitted file is checked by hash, size, mode and path before any
outputs are written. Missing, modified, or symlink-replaced cache files fail closed.
A consumer without the baseline image cannot extract a delta; omit the producer
flag for the original self-contained transport. Existing v1 artifacts remain valid.

`Main CI dependency image` validates builds on PR changes and publishes to GHCR
only on main push/manual main runs, using the repository's ephemeral token.
The published tag includes both main and helper revisions; use the emitted digest.
This workflow does not switch production jobs or publish untrusted PR dependencies.
