# Unit-opacity adoption regression gates

This campaign validates the unchanged measured unit-opacity compiler candidate.
It is not another performance experiment, a merge, or a timeout-cause claim.

The maintained source builder compiles scoped GPU Graphics.Tests, CPU Drawing2D
and CPU UI.Application projects with normal shader/native targets and SDK10.0.403.
No browser-only shader override, native dependency fallback or prebuilt-consumer
waiver is used. Normal corrected native Wgpu and the selected Lavapipe ICD apply.
Software-device validation is not real-hardware or Direct3D12 qualification.

Maintained lanes run CPU Drawing2D/Graphics/UI.Application, UI.Application
integration, complete Graphics GPU and complete UI.Application GPU scopes.
Original pixel tolerances and assertions remain unchanged. A separate nonunit
Opacity0.5 case proves exactly256 legacy instructions through real CPU compilation
and analytic half-red GPU output on legacy and default-record routes. Compact
paint deduplication means this does not claim256 distinct compact paint nodes.
Both Vulkan and Wgpu capacity methods execute separately with unique empty Mesa
cache directories before broader GPU tests; the new helper runs first in each.
The six original capacity cases and assertions remain byte-identical.

New finite floating-image tests cover HDR, negative and small half-float values,
nearest premultiplied sampling and one/four unit wrappers on both render routes.
Exact analytic assertions for these cases do not weaken older pixel oracles.
NaN payloads, rendered signed-zero bits and arbitrary hardware flush behavior are
not declared universally equivalent. Normal factory rejection and CPU negative
zero/lifetime/depth/public budget contracts are separately exercised.

Verification requires fresh maintained discovery inventories, nonempty TRX,
selected method coverage, mandatory regression methods and passed cold cases.
No Drawing2D GPU skip is accepted. Optional mesh/presentation skips outside
Drawing2D in the broader Graphics scope are reported, not passing coverage.
CPU, UI integration and UI GPU scopes require no skipped results. Source hashes
keep the production candidate fixed, and source checks preserve old GPU oracles.

Upload only test results, discovery inventories, device/tool metadata and the
verification report. Existing31-case CPU receipts remain preparation evidence;
normal native compilation and actual software-GPU execution are CI evidence.
