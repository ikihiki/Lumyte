# One hosted original-payload evidence run (local patch, not published)

Diagnostic branch only: diag/browser-hosted-evidence-20261202. No product, normal CI,
prebuilt.py, deadline, oracle, expiry, Chrome/Node/SDK pin or capacity edits.
Parent owns review and the single publication. No local browser/GPU/build measurement.

## Trust boundaries

Workflow checks original source HEAD ece1a436fc51ce7b95ff1bff69b0f4376aa65ce5,
tree 5ed79865cb879128cb62af40b0ab0456aee1ed7a, SDK10.0.403 and unchanged verifier
440113d73475d867072604d1f6cbf2cd1f6fe2c623758d239716639ab4636b02 before browser.
Original artifact15504219729 is fetched ONCE with GH CLI and job actions-read token.
No token value/env dump/headers are logged. Whole original ZIP size1025717527 and
SHA14e9de39b897a9dcc1bb4a53de175bddf758d209c1b5f32ca92b54cdc973a912 must pass
before its single exact regular browser-linux-x64.tar.gz ZIP member is read.
The computed TAR SHA is transitively pinned by that immutable whole-ZIP SHA; it
is recorded and checked again before tar parsing, not independently claimed to
be a preknown TAR hash. No checksum retry or download-artifact warning bypass.

Original manifest raw SHA8507488282c5228363a1b47207a6f57a4c6efbb8a54ec9ee52bb17fef9de4932
is LITERAL; it is not computed from a downloaded manifest and trusted circularly.
The included full3.7MB fixture is the actual original manifest obtained from a
partial ZIP prefix by parent: metadata ONLY, NOT whole-artifact verification.
Its selected205 regular files total27453229bytes. Actual modes:200x0644,
4x0744,1x0755 (corrected from the initial all0644 assumption using real fixture).
Reader checks original source/run/sdk/rid/config/kind and records complete original
identity, including original producer paths, source closure hash and glibc2.39.
No fake GITHUB_RUN_ID or relocation of the normal prebuilt consumer identity.

Only workspace/artifacts/browser/ui-transitions/wwwroot/ regular files are read
from tar. Each file hash/size/type/mode is checked before destination write;
64MB/file and128MB/total caps;205files/exact bytes; index and framework WASM required.
Absolute/traversal/backslash/colon/duplicates/case collisions/ancestor collisions,
links/hardlinks/nonregular archive members fail. No extractall. Original modes
are verified/recorded; extracted static files have execute bits removed.
Output is fresh/private; no overwrites. Partial output from rejection is never
served, because subsequent workflow steps require reader success. Unselected
payload bytes are streamed past only; no SDK/native/NuGet payload execution.

## Execution / verdict

Ubuntu24.04 one job <=30min; read permissions only; checkout credentials false.
Node24.21.0 and Chrome156.0.8078.47 action SHAs pinned. Chrome action may install
ordinary browser dependencies; no other root/system configuration/native profiler.
Direct Node runs unchanged verifier: normal, sequential, same-content, stop on first
non-pass. Every run gets the original fresh profile from unchanged verifier.
Separate frozen V3 sequential follows even original failure, also fresh profile.
Original/probe/decode status retained separately; any failure or allowance makes
job non-green. Exit0 is insufficient: actual pass marker required; ignored known
midpoint/quarantine warnings are inconclusive, never actual pass.
Original software/flight recorder/old opt-ins retained; expired guard untouched.
Direct Node rather than original dotnet Build.Browser.cs wrapper is an explicit
difference. Runtime bytes are exact original publication; no builds/restores.
V3 adds bounded observation overhead; no cost attribution from V3 timings.
Frozen V3 retains20MiB observation cap and4sec export with original rejection.

Static host metadata: CPU vendor/model/signature info, logical/allowed CPU,
cgroup quota/cpuset/memory, kernel/runner image/version/region if available,
Node/Chrome/bundled driver hashes. Actual software adapter evidence remains
unchanged verifier audit logs (bundled library hashes alone do not prove use).
Per actual mode, bounded1Hz read-only pressure samples with UTC/monotonic_ns:
cpu.stat incl nr_throttled/throttled_usec, quota/cpuset, proc CPU steal counters,
CPU PSI/loadavg, optional percore frequency. Missing=null/UNKNOWN. No system-wide
process enumeration/private workloads. Existing flight recorder owns GPU-process
identity. Monitor is in-process and cleared in finally, no orphan sampler process.

## Offline checks completed

    node --test tools/ci/hosted-browser-evidence/*.test.mjs tools/ci/hosted-browser-evidence/v3/*.test.mjs
    python3 -B tools/ci/hosted-browser-evidence/test_static_payload.py

39Node tests (19frozenV3+3source contracts+3verdict+14cgroup resolver) and
10Python actual-manifest/schema/adversarial metadata tests pass. JS syntax and YAML parse pass. Source contract
checks are NOT a real mocked process orchestration integration suite. No actionlint
installed; YAML parse is not GitHub hosted execution validation.

Historical hosted run46780161093 completed the single authorized run: original
three modes and separate V3 passed; exact205 published files verified. This did
NOT reproduce the original failure and does NOT prove a root cause. See retained
evidence in the published hosted-evidence worktree at
artifacts/hosted-run-46780161093/REPORT.md and analysis.json. No automatic rerun.

### Local-only service cgroup collector correction

The published collector read /sys/fs/cgroup root fields while recorded membership
was 0::/system.slice/hosted-compute-agent.service. Root throttle0 does not establish
service throttle0; original service quota/throttle values remain UNKNOWN because
they were not retained. This is a collector defect, not evidence of GPU causality.

Local cgroup.mjs now supplies BOTH host.mjs and pressure.mjs. It parses bounded
/proc/self/cgroup and /proc/self/mountinfo together, decodes only Linux mountinfo
octal040/011/012/134 escapes, and resolves membership relative to the cgroup2
mount root. Explicit namespace-root membership / maps to that mount point;
non-root mismatches and ambiguous mounts are UNKNOWN, never guessed as service.
Leaf and each ancestor through the visible mount root carry raw cpu.max, cpu.stat,
cpu.weight, cpuset.cpus.effective, memory.max and CPU/memory/IO pressure fields.
No effective CPU percentage/capacity is inferred. Hidden ancestors outside the
mount/namespace are not observed. Scope is collector Node process only; Chrome/GPU
process membership remains UNKNOWN unless separately observed elsewhere.

Literal /sys/fs/cgroup root data is preserved separately with explicit root-only
scope, including legacy limits/values keys (not service labels). Resolution
metadata records membership, mountRoot, mountPoint, leaf, mapping, ancestors and
reason. Read failures/caps are status UNKNOWN with null value, never zero.
Membership/mountinfo are re-read per sample so identity changes are not silently
carried forward; this is sequential best-effort collection, not an atomic kernel
snapshot. The resolver reads no other processes or sibling cgroups.

Caps:32 visible hierarchy entries including leaf/mount;16KiB per field;256KiB per
proc metadata file;4096mount/1024membership lines;4096path characters. Invalid or
traversing paths fail closed before hierarchy reads. Existing optional per-core
frequency cap256,1Hz cadence, UTC/monotonic timestamps and procstat/PSI are unchanged.
Tests use the actual recorded service PATH with synthetic mount/counter fixtures;
nonzero test throttles are NOT recovered historical CI values. The regression
fixture explicitly demonstrates old root0 vs service17/4500us; it cannot establish
that hosted run was throttled. At the earlier local-fix stage, no new hosted run, push or workflow change was
authorized; that stage left the published workflow unchanged. The subsequent
11:06 authorization below permits the bounded two-host follow-up. Frozen V3,
verdict and product sources remain unchanged in both stages.

V3 portable SHA256SUMS verifies byte-identical sources; ORIGINAL-SHA256SUMS retains
the external absolute-path original manifest as provenance only.

## Bounded two-host follow-up (2026-12-02 11:06 authorization)

This new authorization supersedes the local-only fix stage above. The service-cgroup branch runs exactly two independent Ubuntu 24.04 allocations (slots 1 and 2), once per slot, fail-fast disabled, maximum parallelism two, unique result artifacts. Provider, region and CPU model are not scheduling constraints: different CPU models or both AWS/Azure are not guaranteed. Retain every outcome; never retry until a preferred host or favorable result appears. Both slots use the original pinned published payload, verifier, assertions and deadlines. The normal CI workflow, PR196, renderer, timeout allowance and shader math remain unchanged.
