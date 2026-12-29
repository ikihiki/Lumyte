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

## Environment-only CI image

`Dependencies.Dockerfile` contains only system packages and pinned tools/SDKs.
Docker and host preparation both invoke `bash tools/setup/setup.sh`.
Use `LUMYTE_ENV_PROFILE=browser` to include the pinned Chrome installation.
Setup does not build the runner or products, restore NuGet/Cargo packages,
precompile native assets, seed caches, or run smoke/SDK verification targets.
Download integrity checks remain part of installing pinned tools.

```bash
bash tools/setup/setup.sh
source tools/setup/activate.sh
# Next: restore the build/package cache, then invoke the build system.
```

For an image build from an exact committed source snapshot:

```bash
LUMYTE_CI_SOURCE_REF=HEAD bash tools/ci/container/build-dependencies.sh lumyte-environment:native native
LUMYTE_CI_SOURCE_REF=HEAD bash tools/ci/container/build-dependencies.sh lumyte-environment:browser browser
```

The image key includes environment configuration, not product sources, package
references, Cargo lockfiles, or native producer recipes. CI activates the installed
environment and immediately enters separate cache restoration. Package caches,
content-addressed build entries, receipts and build-entry transfers are not baked
into the image. Cache inventory checks and test execution belong to later stages,
not environment preparation. Main-only registry publication remains enforced.

The old prefetch/precompiled helpers describe the former cache-bearing image
format; they are not invoked by the environment image build workflow.

`smoke-dependencies.sh IMAGE NEW_OUTPUT_DIRECTORY` is an explicit, separate cache smoke test. It archives the committed checkout into a disposable directory, builds and exports ordinary entries in a tools-only container, then restores and runs the original project in an offline consumer with product compilation forbidden. It does not run during environment preparation.
