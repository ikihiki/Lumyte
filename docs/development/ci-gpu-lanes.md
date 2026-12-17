# CI software GPU lanes

The required GPU lanes run on x64 only:

- Windows 2022: Direct3D12 WARP, using the Direct3D12 GPU test project.
- Linux: Vulkan with the pinned lavapipe runtime.
- Linux: wgpu with the same pinned lavapipe Vulkan ICD.

Artifact-producing native and GPU builds share one producer per RID. Each
producer builds the union of its required roots and transitive references once.
Linux x64 publishes a shared Vulkan/wgpu GPU closure; Windows x64 publishes the
common and Direct3D12 WARP closure. Publication uses --no-build --no-restore.
Vulkan retains cold-cache capacity and documentation-runner pipeline validation.

The common Vulkan/wgpu GPU assembly contains shared helpers that reference both
APIs; both compile-time references are still necessary. Explicit GpuBackend
traits select execution without dropping non-prefixed test names. Drawing and remaining rasterizer contracts run in Vulkan; wgpu lifetime and
image-layer compositor contracts run in wgpu. Hosting contracts carry per-method
backend traits. SVG lowering and hosted UI drawing contracts are CPU tests using
Fake2D; generic paint pixel conformance lives in the Graphics suite. Map command
contracts run on Fake2D in CPU tests; rasterizer-specific fixtures live in
Lumyte.Graphics.Drawing.Conformance.Tests.Gpu. Physical desktop/browser
presentation benchmarks are isolated in
Lumyte.Graphics.Presentation.Benchmark.Tests.Gpu and remain opt-in.

Hardware-specific desktop/browser benchmarks and Radeon-specific integrated
benchmark oracles are not software GPU CI targets. Their sources remain for
opt-in hardware runs. The Direct3D12 lane excludes the hardware mesh triangle
oracle rather than claiming WARP supports that hardware capability.

Native producer Compile calls use --host-only --ci-native-build. Only the
selected x64 software GPU roots are included; ARM64 GPU roots and standalone
benchmark roots are omitted. Required transitive dependencies remain. Linux x64 keeps CPU tests and package source roots. Other native
producers keep Integration, Parley, the documentation/window runner, and Windows
package roots. The independent Quality jobs intentionally retain their complete
host scope to preserve analyzer/format coverage.

## Shared public contracts

The common GPU suite has 51 backend-neutral contract entry points, tagged
GpuContract=Common. Each entry point selects its IGraphicDevice through
GpuContractDevice and uses the same assertions for Vulkan, wgpu and Direct3D12.
The shader target follows the selected backend (SPIR-V, WGSL or DXIL).
Direct3D12 always requests WARP with the debug layer, not a physical adapter.

Both Linux lanes include GpuContract=Common alongside their implementation
traits. The Windows lane publishes the common test assembly and the Direct3D12
implementation assembly, then runs the common contract filter and the
implementation filter independently. The optional end-to-end GPU gate is
explicitly enabled on all three lanes.

This is a shared suite, not a claim that all three backends already pass it.
Unsupported public contract behavior must be exposed by the same assertion,
not hidden through a backend-specific skip. Hardware-only mesh/preview features
remain separate from these software GPU contracts.

## Build/test isolation

native-build-linux-x64 produces one GPU archive shared by the Vulkan/wgpu test
matrix. native-build-windows-x64 produces the WARP archive. Both include SHA-256
files; there are no separate GPU build jobs. The test jobs depend on
those producers and download artifacts from the current workflow run using
strict artifact digest validation. They verify archive checksums before
extraction and run only the published category runner.

Consumers retain LUMYTE_PREBUILT_CONSUMER=1 and disabled native source-build
switches. Host fallback installs tools/runtime only. No dotnet build, restore,
publish or build-runner invocation is part of the test jobs. Provisioning the
software GPU runtime remains a test-machine prerequisite, not a product build.
Integration jobs are unchanged by this separation.

## Local GPU execution

The existing LUMYTE_GRAPHICS_GPU_TESTS=1 opt-in remains sufficient for TestGpu.
Common contracts default to Direct3D12 WARP on Windows and Vulkan on other hosts.
Set LUMYTE_GPU_BACKEND=Vulkan, Wgpu or Direct3D12 to override that default.
For example, run LUMYTE_GRAPHICS_GPU_TESTS=1 LUMYTE_GPU_BACKEND=Wgpu
dotnet run --project build -c Release -- --target TestGpu on a configured host.
Set LUMYTE_GRAPHICS_INTEGRATION_TESTS=1 for the optional end-to-end GPU cases.

## Redistributable WARP

Microsoft.Direct3D.WARP 1.0.23 is pinned in Directory.Packages.props. Only the
release d3d10warp.dll for the SDK host architecture, its license and distributable
files list are copied and published under WARP/. PDB files are not shipped.
The Direct3D12 backend loads that DLL by absolute path before native device
creation and retains it for the process lifetime. It logs the path and version.

Applications can attempt Windows WARP if the redistributable cannot load and
must still check device creation independently. The WARP CI lane sets
LUMYTE_REQUIRE_REDISTRIBUTABLE_WARP=1, making a missing/rejected DLL a failure
instead of silently testing the older OS implementation. No system DLL is
replaced and no Developer Mode exception is required.

See [Microsoft's redistribution announcement](https://devblogs.microsoft.com/directx/warp-is-now-redistributable-with-your-windows-applications/)
and the package README/license for architecture and version restrictions.
