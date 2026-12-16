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
traits select execution without dropping non-prefixed test names. Drawing and
Maps software contracts run in Vulkan; SVG, wgpu lifetime and UI application
contracts run in wgpu; Hosting contracts carry per-method backend traits.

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
