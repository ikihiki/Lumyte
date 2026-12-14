# Test project discovery

Category is encoded in the project filename:

- `*.Tests.csproj`: CPU
- `*.Tests.Gpu.csproj`: GPU
- `*.Tests.Integration.csproj`: Integration

`tests/Categories/Test<Category>.proj` globs only its matching suffix and intersects the canonical solution with the host-platform scope. There are no overlapping mixed test assemblies and no default runtime category filters.

Mixed suites share test-free partial-class fixtures and project dependency `.props`; their test methods live in category source directories and compile into distinct assemblies. Generated Documentation test methods are selected at generation time by `LumyteTestCategory`.

Register each new project in `Lumyte.slnx` and use the correct suffix. Pure executable smoke programs are not managed test assemblies. No JSON inventory must be edited.

See [category publication](testing-category-publication.md) for publication, artifact transport and source-free execution.
