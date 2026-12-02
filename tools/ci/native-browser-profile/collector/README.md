# PNG19 owned-GPU CPU profile — diagnostic branch only

Default OFF. This is a local patch for the single user-approved hosted CI
experiment, not PR197 normal-CI policy, a renderer fix or permission proof.
No local capture, sudo probe, browser/GPU run, build or CI dispatch was performed
while preparing it. Parent owns preflight, review and the one hosted run.

## Environment / artifact interface

- LUMYTE_BROWSER_NATIVE_DIAGNOSTIC=1 only for the original sequential case.
- LUMYTE_BROWSER_PERF is the trusted root-owned installed perf resolved by the
  parent's same-VM permission preflight. No user binary, shell or arbitrary PID.
- GITHUB_ACTIONS=true, GITHUB_REPOSITORY=ikihiki/Lumyte and exact ref
  refs/heads/diag/browser-native-profile-20261202 are required by the controller.
  GITHUB_WORKSPACE and the40-hex GITHUB_SHA identify the reviewed checkout.
- RUNNER_TEMP is the private temporary parent. Set
  LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT to a separate child directory there.
- Canonical public-safe output is exactly
  $LUMYTE_BROWSER_NATIVE_SUMMARY_ROOT/native-profile-summary.json (0600).
  Parent stages ONLY that filename, never a recursive raw-directory glob.

The unprofiled normal case must unset BOTH the diagnostic flag and perf path;
otherwise the pre-existing normal optional profiler remains enabled by its
original configuration. All normal profiler arguments/privilege policy remain
unchanged when this diagnostic flag is OFF. No normal workflow/config edit is
part of this collector patch.

## Trigger and ownership

Existing flightRecorder.request calls optional start/end hooks without awaiting
them. The original action/error, order, pixels and30s automation deadline are
unchanged. Only index19 can start a capture, once; missing GPU/permission/identity
or late attachment is UNKNOWN, not a retry. Other cases/indices cannot attach.
Monotonic start/end mark the actual request, including its failing CDP response.
AttachNs marks sudo launch, NOT a proven kernel perf-attachment timestamp. Delay
and clocks are coarse correlation, not calibrated hardware GPU timestamps.

At PNG19, the existing recorder freshly discovers one actual owned GPU process,
then rechecks browser/GPU PID startTicks, executable, ancestry, mount namespace
and same non-root real/effective/saved/fs UID. It revalidates after awaited spool
setup immediately before launch. PID checks are best-effort snapshots, not an
atomic pidfd attachment guarantee. No cached Node PID or arbitrary target is used.

The fixed root entry is sudo -n /usr/bin/timeout --signal=INT --kill-after=2s
90s /usr/bin/python3 -I -B -S ROOT/collector/root_launcher.py. Python, timeout,
sudo and perf have root-owned/non-writable binary/parent checks. A bounded64KiB
strict proof is sent through stdin, never command strings or a job-environment
proxy. Repo/ref/workspace/SHA context travels in this fixed proof because sudo
env_reset removes GITHUB variables; these caller-provided CI labels are routing
guards, NOT the privilege security boundary. SUDO_UID comes from sudo itself.

The root launcher checks euid0/non-root SUDO_UID, GPU and browser identities, all
four UIDs of every exact live ancestor, exe/startTicks/parent/mount namespace,
GPU process type, trusted perf ownership and the reviewed launcher path/hash.
It opens the fresh caller-owned0700 spool via O_NOFOLLOW directory components,
pins cwd and rejects existing entries. It then synchronously rechecks browser
and GPU before exec. The reviewed CI checkout/controller is trusted; these
snapshot checks are not an atomic identity or hostile-caller filesystem broker.
A numeric-PID reuse gap between final check and perf opening PID STILL EXISTS.
No pidfd support, ptrace stop, process pause, fork supervisor or generic root
command is invented. The parent must accept that residual race before the run.

Only fixed perf record -e cpu-clock:u -F49 --call-graph fp --no-inherit,
--clockid mono --timestamp --no-buildid-cache -m256,8M/2-file rotation,
-o gpu.perf.data -p ONE_GPU_PID is execed in that private cwd. No system/UID-wide sampling, kernel
samples, DWARF stack bytes, user registers, policy edits or other privilege tools.
Existing GPU threads are sampled; newly created threads/descendants are excluded
by --no-inherit. Missing thread activity is UNKNOWN, not proof of no CPU work.

The root-owned timeout bounds root perf independently to90s plus2s kill grace;
the caller need not have permission to signal root. The controller does not send
signals to arbitrary PIDs. End-of-request freezes the analysis window, not the
root process lifetime: root sampling may continue until its bound, but later
work is excluded using report --time start,end and --pid. One diagnostic finish
budget is95s after the PNG request outcome (stricter than after the later case
outcome), including private analysis; time already spent dumping Chrome tracing
is deducted rather than extending that budget.
Unsettled setup can never launch after end/finish; its late local spool is cleaned.
If terminal proof is missing, analysis is skipped and private cleanup is deferred
until the owned child becomes terminal. No live-root profile is publicly copied.

## Raw/private boundary and parser

Raw files live only in a fresh0700 private directory outside SUMMARY_ROOT. Raw
stderr is ignored; report stdout is bounded private memory, never a job log or
public artifact. Diagnostic finish bypasses the existing nativeFiles copy branch.
Only sanitized summary data can reach processes.json/public summary. Raw files
are cleaned after terminal/analysis; denied cleanup is explicitly UNKNOWN/private.
Command environments do not inherit job secrets; DEBUGINFOD_URLS is empty per
spawn, not a global setting. CI permission denial must stop at parent preflight;
there is no sysctl/paranoid/setcap/sudoers fallback.

Private analysis uses maintained perf report --stdio --stdio-color never,
--no-children --call-graph none --no-demangle --sort dso,symbol,
--fields overhead,sample,dso,symbol --field-separator ';', exact PID/time window.
Local help confirmed these options; maintained Linux v6.8 builtin-report.c,
hists__fprintf_nr_sample_events, confirms convert_unit sample headers AND optional
time-slices suffix ([maintained header source](https://github.com/torvalds/linux/blob/v6.8/tools/perf/builtin-report.c)).
The maintained ui/hist.c format table confirms Overhead/Samples and the percent
field punctuation; no native capture was used to manufacture the fixture.
report.fixture.txt is a small representative maintained-layout fixture, NOT a
captured native profile. Tests include 5K/5.88K/1M/12.34M headers. Display values
stay approximate strings; exact sample counts come only from integer data rows,
not multiplying rounded K/M values. Missing loss/schema is UNKNOWN, never zero.

Boundaries:3 regular rotated segments/64MiB raw;1MiB report input per segment;
256 retained symbol rows,9 allowlisted module bins. All VALID rows contribute to
moduleTotals even beyond the symbol cap; omittedSamples/truncated and partial
symbol selection are explicit. Retained symbols are first-distinct, sorted by
represented count, NOT guaranteed globally hottest symbols. Only exact approved
public names survive; other names/addresses are hashes. Module paths reduce to
allowlisted basenames or OTHER/ANONYMOUS_UNKNOWN. Exact mapping strings
swiftshader_jit, [anon:swiftshader_jit], memfd:swiftshader_jit (deleted), and the
leading-slash memfd form map only to fixed SWIFTSHADER_JIT. Arbitrary jit-like
names stay OTHER; this coarse mapping is not any shader/compile attribution.
No numeric-address schema
extension or invented DSO offsets is included. Malformed/oversized source fails
closed; a1MiB source overflow cannot establish complete module totals.

Summary: diagnosticOnly, approvedCiSudoOnly, rawExport=false, attempted,
window.startNs/endNs, attachNs/delayNs, ownedGpu identity, captureExit, report and
samplesObserved. Report has status, samples, lost, headers (rounded displays),
moduleTotals, rows {module,symbol,symbolHash,samples}, omittedSamples/truncated.
Only positive parsed window rows set samplesObserved=true. Whole capture status
stays UNKNOWN when coverage is unproven/time-bound/partial. Lost counts describe
retained files, not proven window-only loss. Zero-row segments are accepted as
empty only with valid explicit zero headers; they never invent sample evidence.

FP unwinding, stripped symbols, JIT mappings and rotating history may be
incomplete. Module/hash hotspots are NOT automatic compile-vs-raster proof.
Sampling perturbs CPU behavior; a pass under profiling is not a failure repair.
The original normal/sequential exit statuses remain authoritative and separate;
summary failure cannot replace a ManagedError or turn CI green.

## One recursive public codec

public-summary.mjs exports publicSummary(value), isPublicSummary(value) and the
fixed allowlists/constants. It reconstructs every nested object/array, rejects
unknown keys, accessors, private strings, unapproved symbols and nonfinite or
inconsistent numeric fields. Limitations/clock/coverage text is constant, never
copied from input. Invalid input becomes fixed public-schema-rejected UNKNOWN
with samplesObserved=false and null unknown counts/attempt state, never a fake0.
Both the canonical file and controller return use this codec; process-recorder
reapplies it to the nativeDiagnostic member before returning/writing processes.json.

Parent staging must project BOTH paths with the same standalone pure CLI:

    node tools/ci/native-browser-profile/collector/public-summary.mjs --check < input.json

It reads bounded JSON stdin only, imports no profiler, and emits reconstructed
public JSON. --check exits1 for invalid input (stdout is still a safe UNKNOWN);
without --check it is a fail-closed projector. Stage the projected bytes, not the
unchecked original. For processes.json extract/project/replace only the exact
nativeDiagnostic field. public-summary.fixture.json is a canonical FAKE test
fixture with synthetic observations, not a real native capture. NativeError
remains empty in diagnostic mode and raw nativeFiles export stays disabled.

## Fake-only checks

    node --test tools/ci/native-browser-profile/collector/*.test.mjs
    python3 -B tools/ci/native-browser-profile/collector/test_root_launcher.py -v

Tests mock every privileged launch, clock, private filesystem and perf output;
actual recorder ownership integration uses fake /proc records. Root launcher
tests inject proc/fs/exec: no real sudo, perf or root exec is performed. They cover PNG19
only/one attempt, UID/PID races, no inheritance/raw export, late setup, root
terminal timeout, window filtering, bounded redaction and original failed verdict.
Actual sudo capability, perf output on the chosen runner and matching symbols
remain unproven until the parent's single permission preflight/capture.

## Report-format regression (offline, no process capture)

Run46857142836 passed the permission preflight and both original cases on an
Intel/AWS host. Its native result was UNKNOWN/unrecognized-report-schema; no
accepted sample counts or module costs were recovered. The exact private report
line is unavailable, and the historical timeout did not recur on that host.

The offline generator writes five fabricated perf-format events, not observations
of any process. Running the installed perf7.0.14 report against that synthetic file
reproduced parser rejection: actual headers contain padded fields and may add the
fixed IPC/IPC Coverage column even with explicit report fields. The corrected
parser accepts the exact padded four-column layout and the known fifth column
only with its no-IPC placeholder; unknown columns and unexpected IPC values still
fail closed. Paths and numeric symbols remain redacted. The synthetic perf7
fixture does not prove the exact incompatible token in the CI perf6.8.12 output.

A report-only compatibility step uses the actual installed CI perf on five
fabricated events before downloading the application or attempting a GPU capture.
It must parse exactly five events. This check neither opens perf events nor
attaches to PID4242; that PID exists only inside the synthetic input file.

    python3 tools/ci/native-browser-profile/collector/generate_synthetic_perf.py /tmp/synthetic.perf.data

Use the same report arguments documented above with --pid4242 and --time1,2,
then pass the private text file to check_report_format.mjs. Never treat the
synthetic-format-verified result as profiler permission or real CPU cost evidence.
