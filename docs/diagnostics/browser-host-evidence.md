# Browser host evidence (opt-in normal CI telemetry)

This extends the existing browser process/flight recorder, not a replay harness,
renderer fix, timing waiver or additional browser scenario. The normal
ui-transitions integration step alone sets `LUMYTE_BROWSER_HOST_EVIDENCE=1`.
Default OFF performs no new host/cgroup/hash I/O. Existing browser arguments,
assertions, 30s deadlines, sequencing, exit status, quarantine policy and native
perf arguments/privilege policy are unchanged.

## Retention and ownership

The existing flight recorder starts the process recorder before Page.navigate.
On failure or an existing slow-PNG trigger, the existing artifact directory holds
`processes.json`. The flight manifest points to it; existing always-upload of
artifacts/test-results includes it. Fast passes do not create this artifact.
No new GPU/API calls, JS observer, maps, fences or system-wide process enumeration.

Host evidence lives in top-level hostEvidence and each retained sample's
hostEvidence. Basic host facts are gathered before optional executable hashing;
a slow/unavailable hash must not discard already gathered CPU facts. Capture
start/end UTC, monotonic_ns, elapsed time and diagnostic budget are recorded.
Only explicit CPU vendor/model/family/stepping/flags/cache/core fields, kernel,
Node and whitelisted non-secret runner/job identities are retained. No raw argv,
environment dumps, credentials, arbitrary read errors or private documents.

The process recorder discovers descendants of its owned Chrome PID. Browser,
GPU and renderer evidence carries PID, kernel startTicks, direct parent,
executable and the discovered ancestry. Those identities and ancestry are
rechecked before/after metadata capture. A differing mount namespace is UNKNOWN,
not a path interpreted in the wrong namespace. Reused/exited/unproven PIDs are
UNKNOWN. Collector Node membership is never substituted for GPU membership.
A process with unchanged executable/PID is still not an atomic kernel snapshot.
Ordinary process-exit/readlink verification errors become redacted UNKNOWN for
that process only; already verified browser/GPU records in the sample survive.

Each owned PID's cgroup + mountinfo are resolved together. A matching cgroup2
mount root maps to the visible leaf; delegated mounts and explicit namespace-root
membership are supported. Non-root mismatches, multiple candidates, unsupported
v1, malformed/traversing paths and failed reads are UNKNOWN. Raw leaf-to-visible-
mount hierarchy records cpu.max, cpu.stat, cpu.weight, cpuset.cpus.effective,
memory.max and CPU/memory/IO pressure. Literal /sys/fs/cgroup root is retained
separately and labeled root-only, not inferred service. Equal hierarchy samples
can share a group ID; process-specific membership/resolution is retained.
No physical CPU capacity or effective quota percentage is inferred; constraints
outside the visible namespace remain unknown. Root throttle0 is not service0.

Each bounded existing sample also captures public CPU PSI, per-core CPU counters
(including steal), loadavg and optional per-core frequency. Missing/denied/capped
values have UNKNOWN/null status, never a substituted zero. Clock alignment gives
coarse correlation with existing frame stage14/PNG/queue-fence logs, not native
shader/JIT attribution or hardware GPU timestamps.

## Budgets and limitations

- Existing 1s process cadence and default120 retained samples;8 owned children
  plus browser; bounded32 ancestry/depth;256 optional frequencies.
- Cgroup fields16KiB each; proc membership/mountinfo256KiB;4096 mount lines,
  1024 membership lines,4096 path characters; paths cannot traverse above mount.
- Startup basic-facts phase <=250ms within a1500ms total diagnostic allocation;
  optional hashes use only the remaining allocation. Each host sample200ms;
  optional frequency enumeration has a20ms sub-budget so it cannot discard
  already collected owned cgroup evidence just by hanging.
  opt-in finish waits at most250ms for a pending process sampler. These are
  collector budgets, not changed verifier deadlines or performance assertions.
- Chrome executable plus bundled SwiftShader/ICD/Vulkan SHA256 are streamed with
  64KiB buffers and a shared1GiB byte cap. Owned executable identity is checked;
  paths are its executable and fixed sibling library names. Hashes do not prove
  those libraries were loaded; unchanged application adapter audit remains proof
  of actual software-adapter selection.
- Retained host payload is capped at8MiB with wrapper reserve. Oldest sample
  leases are released/evicted so telemetry remains a rolling recent tail even
  beyond120s; it does not stop collecting after120 initial attempts. Final
  retained processes.json is capped8MiB, dropping oldest samples with explicit
  dropped/truncated flags if necessary. Existing native binary segments retain
  their separate unchanged native byte policy.
- Timeouts abort further collector reads/hashes and discard late results; timers
  are cleared. OS/injected reads already blocked in a syscall may be uncancelable:
  they are not awaited past the diagnostic budget and cannot write late artifact
  data. At most one raw diagnostic operation may remain outstanding: no new
  collection starts until the original work AND any nested raw read/hash/list/
  identity check settle. This includes an optional frequency list after its
  shorter timeout has already returned the outer sample. Later attempts report
  UNKNOWN pending-io, not a new queued operation; startup facts blocked in I/O
  also prevent optional hashing. Already captured CPU facts survive a hung hash.
  Gate cleanup changes internal state only, not finalized metadata/artifacts.
  Hashing checks abort between64KiB reads and closes its owned descriptor
  when an in-flight read returns. No detached host sampler is started.
- Existing optional native-perf setup rechecks shutdown after PID validation,
  temporary-directory creation and chmod, and immediately before launch. Its
  pending spool stays local until safe launch; canceled/failed setup cleans that
  local spool rather than publishing it after finish. Native command arguments,
  attachment identity checks and no-escalation policy remain unchanged.

Pre-navigation disk hashing and sampling add bounded CPU/I/O overhead: this is
NOT behavior-free timing equivalence. Failure/slow captures aid investigation,
not proof of cause. No automatic extra CI runs/retries are introduced. Prior
hosted run46780161093 passed on the original static payload. Subsequently normal
CI [46804174220](https://github.com/ikihiki/Lumyte/actions/runs/46804174220/job/143205801420)
reproduced the same sequential PNG19/30s failure class and retained68 verified
owned-GPU service observations. That CI remains failed: this collector correction
is not a renderer repair. The visible service/ancestor bandwidth counters showed
no observed throttle delta; hidden contention and compile-versus-execution cost
remain unproven. Native stacks were unavailable, and old quotas cannot be recovered.
See [earlier investigation](browser-transitions-ci-43742344302.md) for the boundary
and attribution limitations.

## Tests

The normal browser-contract runner explicitly includes
`tools/graphics/browser-host-evidence.test.mjs` alongside process/flight tests.
Fixtures cover actual recorded service path with synthetic root0/leaf17 counters,
namespace/path bounds, PID reuse before/after, missing/denied/hung/capped I/O,
stream hashes, OFF-path no extra I/O, late-result rejection, failure/slow retention,
fast-pass discard and unchanged original exception identity/stack. Deferred native
setup tests cover shutdown at each await (host evidence ON/OFF), bounded pending
finish, late local-spool cleanup, setup failure and duplicate finish; renderer exit
tests preserve prior GPU records before/after verification errors. Those counters
are test data, not recovered historical CI values. No browser/GPU/build run is
part of these unit tests; parent-owned functional delivery smoke and fresh build
remain separate gates.
