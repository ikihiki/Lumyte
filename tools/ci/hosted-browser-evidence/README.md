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

    node --test tools/ci/hosted-browser-evidence/contracts.test.mjs tools/ci/hosted-browser-evidence/v3/*.test.mjs
    python3 -B tools/ci/hosted-browser-evidence/test_static_payload.py

22Node tests (19frozenV3+3source contracts) and10Python actual-manifest/schema/
adversarial metadata tests pass. JS syntax and YAML parse pass. Source contract
checks are NOT a real mocked process orchestration integration suite. No actionlint
installed; YAML parse is not GitHub hosted execution validation.

Important unmeasured gates: full ZIP verification and205actual file-hash extraction
have NOT run locally (only actual manifest available); ZIP successful extraction,
actual browser orchestration, pressure sampler I/O behavior, Chrome action/network
and hosted reproduction remain untested until authorized parent hosted run.
No claim of CI failure reproduction or performance improvement before that run.

V3 portable SHA256SUMS verifies byte-identical sources; ORIGINAL-SHA256SUMS retains
the external absolute-path original manifest as provenance only.
