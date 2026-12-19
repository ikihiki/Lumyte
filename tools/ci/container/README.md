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
The native profile does not prepare browser/GPU-only additions or AOT-specific
RID packages. Use the gpu/browser profiles below for DXC, Lavapipe configuration,
Chrome, WebAssembly and Python browser dependencies. vcpkg assets and AOT-specific
RID packages are outside these profiles.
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

## Browser and GPU profiles

The second build-helper argument selects `native`, `gpu`, or `browser`. Native
stays lean: browser and GPU-only additions do not enter its final image.

```bash
bash tools/ci/container/build-dependencies.sh lumyte-ci-dependencies:browser browser
bash tools/ci/container/smoke-browser-gpu.sh lumyte-ci-dependencies:browser /absolute/new/evidence
```

`gpu` additionally prepares the repository's Lavapipe ICD and checksum-pinned
DXC. `browser` extends GPU with the same pinned Chrome for Testing version used
by CI, bundled SwiftShader and browser OS libraries, the pinned wasm-tools workload
set, nightly Rust/rust-src for Parley WebAssembly, browser-wasm NuGet assets, a
verified private Python and Playwright 1.58.0 wheels. Chrome's HTTPS archive is
SHA-256 pinned in `chrome.json`; updating Chrome requires changing both version
and checksum. No browser is downloaded during the smoke run.

The browser/GPU smoke runs with networking disabled. It exercises the actual
Lavapipe CPU device with the existing Vulkan buffer transfer/readback smoke,
compiles SPIR-V and DXIL with Slang, restores/publishes the real .NET Graphics
Browser sample from cached dependencies, then runs the existing browser verifier
with the software-WebGPU audit required. It also installs/imports Playwright from
local wheels only. Native Vulkan and browser SwiftShader are intentionally distinct:
`VK_DRIVER_FILES` is scoped to native probes, never globally forced on Chrome.

The browser image exposes `CHROME`, `LUMYTE_LAVAPIPE_ICD`, and `PIP_FIND_LINKS`.
Pass `--python "$(cat /opt/lumyte/python-path)"` when an entry point needs the
prefetched private Python. These are environment checks plus a real Graphics
browser sample, not a claim that every UI/audio/GPU regression suite has run.
Browser publication is main-only at `ghcr.io/<owner>/<repo>/ci-browser-dependencies`;
PR jobs validate without publishing. Production CI adoption and cold-image
end-to-end timing remain separate from preparing and validating the environment.

## Published-image CPU rollout and manual comparison

Normal `composition.yml` runs exactly one `cpu-linux-x64` job using the published
native image by digest. It does not run setup-dotnet, mise installation, APT runtime
installation, or a dependency-cache restore/save inside that image-backed job.
The previous baseline is retained only in `ci-cpu-image-comparison.yml`, which has
`workflow_dispatch` and no push/PR trigger. The earlier runtime microbenchmark is
also manual-only, avoiding repeated image builds and duplicate tests in ordinary CI.
Producer jobs and Windows/ARM jobs not migrated to images still need their setup.

The manual comparison builds one native artifact, then runs the original host CPU
job and the image job against that same artifact and complete CPU scope, concurrency
4. Both prohibit product rebuild/restore. Cold-pull timing requires the published
image to be absent on a fresh runner. The normal CPU job also measures pull explicitly.

Image-backed Linux jobs use GitHub Actions `container.image` with the digest
returned by the resolver. Producers and consumers share the container workspace
layout (`/__w/...`); do not mix old host-path full prebuilt archives with new job
container archives. Archives remain scoped to the same run and source identity.

`.github/actions/initialize-ci` activates the installed tools once and writes a
small `BASH_ENV` activation file for subsequent Bash steps. It keeps NuGet at the
writable workspace root. Test jobs do not seed build dependencies. Credentials
for the initial image pull are supplied through `container.credentials`; they
are not copied into the activation file. No nested Docker or socket mount is used.
An empty resolver image retains the existing explicit host-setup fallback; the
initializer then activates the provisioned workspace tools instead of `/opt`.

Compare full job timings, including image pull and artifact transport, not just
test duration. Job-container startup and hosted runner behavior still require CI
verification; local initialization fixtures do not prove cold-run performance.

## Image-backed build producers

Linux x64 native and browser producers use the published browser/GPU image because
native Slang compilation also needs DXC. They do not run setup-dotnet, mise install,
APT, or the dependency-cache composite. The common initialization action seeds the writable producer NuGet root from
the image once, and copies DXC/Lavapipe runtime closure into the prebuilt artifact
for consumers that still use host setup. Only changed/new PR packages need restore.
The build runner itself is compiled from the current checkout before product builds;
no stale main build-runner executable is reused.

The Cargo **compilation** cache remains: image mode fingerprints the installed
Rust/compiler directly, without toolchain setup. This caches product intermediates,
not dependencies already supplied by the image. Browser publication verifies the
installed workload-set version and wasm-tools listing and does not run `workload
install` when image mode is selected. A missing/mismatched workload fails closed.
Nested native workers reuse the image's verified Python via `LUMYTE_PYTHON` unless
an explicit `--python` overrides it. Test mode still prohibits product restoration.

AOT, Windows and ARM producers have not been moved to these images. Their platform
setup is retained rather than using a Linux x64 image or assuming missing AOT
compiler prerequisites exist. Those require appropriately built/published images.

## Precompiled native and Wasm Cargo dependencies

Newly built dependency images compile the normal Cargo graphs from main at the
exact hosted-CI source path `/home/runner/work/Lumyte/Lumyte`. Native Parley, usvg,
and wgpu target caches are stored in `/opt/lumyte/prebuilt-cargo/native`. The browser
image adds a separate Wasm cache, including `-Zbuild-std=std,panic_abort`, under
`/opt/lumyte/prebuilt-cargo/browser`; it does not duplicate the native cache layer.
Verified Wgpu source/header/libclang prerequisites and license notices are retained.

`cargo-prebuilt.py seed` verifies compiler versions, SDK/workload, OS/architecture,
compile flags, recipe hashes, every file's SHA-256/size/mode, path safety and existing
outputs before writing. Copies preserve mtime. It never replaces differing PR build
outputs. An incompatible compiler/recipe returns a distinct status and requests a
fresh standard build; corruption is an error, not a silent fallback. Added/changed
product sources are still evaluated by Cargo, not bypassed by copying staged libs.

The common initialization action seeds these standard target caches once per image/workspace.
When present and compatible, normal CI skips both restore and save of the older
GitHub native-compilation cache. Previously published images lacking the compiled
cache keep the existing fallback until a new main image is published and its digest
is pinned. The existing immutable-artifact consumers retain `--no-build --no-restore`.

Image construction runs the normal native/Wasm builds and repeats them, rejecting
any dependency or Rust-standard-library `Compiling` event. Fresh-container smoke
runs offline, restores the cache into a new source snapshot at the same path, and
allows recompilation only of Lumyte's changed root crates. It verifies both actual
Cargo completion and the absence of dependency/std recompilation, including colored
logs. No product compiler is simply disabled to obtain a green check.

```bash
bash tools/ci/container/smoke-precompiled.sh IMAGE browser /absolute/new/evidence
```

After changing this image recipe, publish new images from main and update the
consumer digests. Existing registry digests cannot acquire new prebuilt caches.
This is Linux-image coverage; Windows/ARM/AOT image adoption remains separate.

## Dependency-key discovery (no digest-edit PR per merge)

`image-map.py` stores the mapping in GHCR itself:
`ghcr.io/<owner>/<repo>/ci-{native,browser}-dependencies:deps-v1-<sha256>`.
NuGet package versions for product, tests, samples and build tools are declared
once in root `Directory.Packages.props` (NuGet Central Package Management).
Projects reference package IDs without local versions. Image construction restores
the complete central package inventory, including both Agility SDK channels; the
locally generated setup-smoke package is not an external dependency.

The key hashes this central NuGet declaration and feed configuration, SDK/mise,
native Cargo manifests/locks, tool-prefetch recipes, image helpers and
`image-policy.json`, with separate profile domains. Project files, imported
`.props`/`.targets`, analyzer settings and ordinary product `.cs`/`.rs` changes do
not change the key. Adding a reference to an already central package therefore
reuses the image; adding/updating a central package creates a new key. Increment policy `epoch`
for an intentional OS/base-image security refresh; a mutable SDK base tag alone
must not overwrite an existing key. GPU/browser builds still validate their tool
compatibility and standard Cargo evaluates changed product sources.

Normal CI has one `resolve-ci-images` job. It queries only these key tags, verifies
the returned manifest digest and platform, then exports native/browser `@sha256`
references to all image-backed jobs. Later jobs never re-resolve the tag. Keys,
mode and exact digests are recorded in job logs and GitHub Actions Summary.
Credentials are sent only to GHCR's expected HTTPS token endpoint; redirects are
refused. Authentication, network and integrity errors fail instead of silently
changing execution modes.

If either matching tag is genuinely absent (HTTP 404), the whole run explicitly
selects host fallback: native/browser producers use their original SDK/dependency
setup, CPU uses tools/runtime-only setup, and immutable product consumers still
cannot compile or restore. No `latest` image or arbitrary main build is selected.
This permits dependency-update PRs to pass before their trusted main images exist.
The next trusted main publication creates those tags; subsequent matching runs
use the prebuilt images without changing the workflow. Manual A/B refuses missing
images rather than mistakenly reporting a host-vs-host comparison.

The main publisher first checks whether the key already exists. If so, it reuses
that record and skips rebuilding. A new key is published only after the image's
full build and offline/warm smoke checks pass, and only from main. Publication
checks the local image's key label and never retags/pushes an existing key.
Main publication is serialized by the workflow concurrency group; PR tokens never
publish. Administrators with separate registry write access must also respect the
no-overwrite rule (GHCR tags are not inherently immutable). Runtime digest snapshots
remain immutable even if someone later violates that administrative rule.

A merge that changes only product sources needs no image rebuild or digest edit.
A dependency/recipe change may use host fallback until main publishes its new key.

### Image-backed test consumers

Linux x64 CPU uses the native dependency image. Integration (including diagnostic
Chrome), GPU, Quality and the seven browser suites use the browser image, which
also includes DXC, Lavapipe and Chrome/SwiftShader. AOT execution shards use the
native image. The resolver supplies one immutable digest per profile per run.
SDK/mise/Chrome/APT provisioning runs only in explicit host fallback mode.
Windows remains a host consumer. Linux ARM64 uses a separate native image and
resolver, with explicit host fallback until its matching key is published. Build artifacts still come from this run's producer;
dependency images never replace product output identity checks.

All migrated shell commands use the test wrapper, keeping producer workspace and
NuGet paths unchanged. Browser/preview flags are explicitly forwarded; registry
credentials and host Chrome paths are not. GPU fingerprints are computed inside
the same runtime as the tests and shader caches stay in the host workspace.
The optional transition-suite perf sampler is discovered if already present;
image-backed tests do not install kernel-dependent perf packages at runtime.
Process telemetry and Chrome tracing remain enabled when perf is unavailable.

### Native ARM64 images

`native-arm64` is built on `ubuntu-24.04-arm`, never emulated on x64. It uses the
GPU Docker target to include native DXC/Lavapipe as well as NuGet, Rust and Cargo
precompiled dependencies; Chrome is not installed (the pinned Chrome archive is
x64-only). DXC is compiled from its pinned source for ARM64 during image creation.
The image key includes the ARM64 profile/platform and uses a separate GHCR package
`ci-native-arm64-dependencies`. The resolver does not couple ARM64 availability to
x64 image availability. Native build and Integration skip SDK/mise provisioning
only when the matching ARM64 image is published. Fresh offline dependency/cache
smokes must succeed before a main-only publication. First PR runs can validate
image production but use host fallback until trusted main publishes the key.
Windows host toolchains and browser-x64 workloads are not replaced by ARM64 images.

Native images explicitly include `dbus-daemon` and `libglib2.0-bin` (gdbus).
The CEF-free supervisor lifecycle suite still creates a private portal bus, so
these are required even when Chrome/GTK are absent. Fresh offline precompiled
smoke runs check these commands and execute the actual Cargo lifecycle suite
before publication for every image profile and CPU architecture.

### Test selection and published execution

Each existing category `.proj` is a traversal entry point. Its `ProjectReference`
items identify test and support roots; ordinary SDK project references resolve
the product/Fake dependency closure transitively. The C# native solution projection
builds products only and no longer collects or lists test roots.

```bash
dotnet build tests/Categories/TestCpu.proj -c Release
dotnet publish tests/Categories/TestCpu.proj -c Release --no-build --no-restore
```

The preparation stage restores and builds category references with shared
configuration. CI publication always uses `--no-build --no-restore` and only
places completed outputs into separate directories. Support publications remain
under `_support`; only test references enter the generated execution inventory.
Missing outputs must fail publication rather than trigger restoration or build.
This is a custom traversal using normal project-reference builds, not a claim
that MSBuild static `-graphBuild` is supported by the dynamic category discovery.

Published category runners execute each assembly from its own publication
directory. They use the generated `projects.txt` inventory, not the source
solution or project files. Keep required content in the published closure;
repository working-directory files must not be used to repair missing assets.
