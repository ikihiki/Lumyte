# Build-domain logic tests

This project tests benchmark selection/evaluation, component screening,
notifications and installed DXC artifact integrity directly in process.

It does not replay Fallout target selection, argument combinations, native
bootstrap commands or fake publish protocols. Those orchestration-only tests and
their fake-tool executable / runner-staging fixture were removed when CI switched
to explicit Fallout targets.

```sh
dotnet test tests/Tools/Lumyte.Build.Tests -c Release
```

Build and target smoke instructions:
[Target verification](../../../build/TASK-VERIFICATION.md).
Test projects are discovered by conventional names:
[Discovery](../../../docs/testing-lane-discovery.md).
