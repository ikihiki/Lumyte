# CI software GPU lanes

The required GPU lanes run on x64 only:
- Windows 2022: Direct3D12 WARP, using the Direct3D12 GPU test project.
- Linux: Vulkan with the pinned lavapipe runtime.
- Linux: wgpu with the same pinned lavapipe Vulkan ICD.

Each lane restores, builds and publishes its selected category roots and their
transitive project references. It does not build the entire solution or depend
on a native producer's all-backend GPU artifact. Vulkan retains cold-cache
capacity and documentation-runner pipeline validation.

The common Vulkan/wgpu GPU assembly contains shared helpers that reference both
APIs; both compile-time references are still necessary. Explicit GpuBackend
traits select execution without dropping non-prefixed test names. Drawing and
Maps software contracts run in Vulkan; SVG, wgpu lifetime and UI application
contracts run in wgpu; Hosting contracts carry per-method backend traits.

Hardware-specific desktop/browser benchmarks and Radeon-specific integrated
benchmark oracles are not software GPU CI targets. Their sources remain for
opt-in hardware runs. The Direct3D12 lane excludes the hardware mesh triangle
oracle rather than claiming WARP supports that hardware capability.

Native producer Compile calls use --host-only --ci-native-build. GPU projects
and standalone benchmark roots are omitted; required transitive dependencies
remain. Linux x64 keeps CPU tests and package source roots. Other native
producers keep Integration, Parley, the documentation/window runner, and Windows
package roots. The independent Quality jobs intentionally retain their complete
host scope to preserve analyzer/format coverage.
