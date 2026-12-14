# Explicit Fallout targets

CI tasks are ordinary Fallout targets with fixed dependencies. Lane, suite,
platform, browser-case, build-kind, distribution-output and quality-scope CLI
dispatchers have been removed; obsolete options are not compatibility aliases.

## Call replacements

- `Test --lane cpu` → `TestCpu`
- `Test --lane integration` → `TestIntegration`
- `Test --lane gpu` → `TestGpu`
- GPU lane plus pipeline validation → `TestGpuValidation`
- Browser cases → `TestBrowserGraphics`, `TestBrowserText`,
  `TestBrowserUiApplication`, `TestBrowserUiNavigation`, `TestBrowserUiPages`,
  `TestBrowserUiTransitions`, `TestBrowserAudio`
- `TestBrowser` aggregates Graphics and Audio. Broad sample checks are available
  through `TestBrowserSamples` or their explicit leaf targets.
- AOT groups → `TestAotGroup1`, `TestAotGroup2`; `TestAot` runs both.
- Browser/AOT publications → `PublishBrowser`, `PublishAot`
- JS contracts, X11 and process checks → `TestBrowserContracts`, `TestWindowing`,
  `TestDiagnosticsProcesses`, `TestDiagnosticsUi`
- Native supervisor and Rust → `TestNative`, `TestRust`
- UI leaves → `TestUiLayout`, `TestUiControls`, `TestUiMenus`, etc.
  Supported strict AOT leaves append `Aot`, for example `TestUiLayoutAot`.
- Packages → `Pack`; downloaded binaries needing metadata restore → `PackPrebuilt`
- Window sample/gallery → `PublishWindowSample`, `DiagnosticGallery`
- Format checks → `CheckManagedFormat`, `CheckNativeFormat`, `CheckMarkdown`
- Fixes → `FormatManaged`, `FormatNative`, `FormatMarkdown`

Compile remains the default target. Test defaults to the CPU target. Common
configuration, project, host and no-build/no-restore parameters remain. Native
backend/bootstrap and benchmark commands retain their domain-specific parameters;
they are not aliases for CI test lanes.

## Discovery and tests

See [test project discovery](../docs/testing-lane-discovery.md) and
[published category execution](../docs/testing-category-publication.md).
`PublishTestCpu`, `PublishTestIntegration`, and `PublishTestGpu` publish separate
category payloads. The corresponding Test targets consume published DLLs;
`--no-build` requires an existing publication and never falls back to bin/obj.
TestLanes.json, the lane-inventory discoverer, fake CLI tools and the runner
staging fixture have been removed. Build wiring is exercised by CI's real target
invocations. Pure benchmark evaluation, screening and installed-artifact integrity
logic retains ordinary direct unit tests; it does not spawn the build CLI for each
argument permutation.

Publication, runtime provisioning, artifact extraction and credential boundaries
remain separate CI jobs. This refactor does not claim to make external tools or
packaging algorithms intrinsically test-free.
