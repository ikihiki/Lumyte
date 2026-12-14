# Target verification

Build the runner and inspect its actual Fallout target graph:

```sh
dotnet build build -c Release
dotnet run --project build -c Release --no-build --no-restore -- --help
dotnet run --project build -c Release --no-build --no-restore -- --target PublishTestCpu --project tests/Tools/Lumyte.Build.Tests --no-build --no-restore
dotnet run --project build -c Release --no-build --no-restore -- --target PublishTestIntegration --project tests/Tools/Lumyte.Build.Tests/Lumyte.Build.Tests.Integration.csproj --no-build --no-restore
dotnet run --project build -c Release --no-build --no-restore -- --target TestCpu --project tests/Tools/Lumyte.Build.Tests --no-build --no-restore
dotnet run --project build -c Release --no-build --no-restore -- --target TestIntegration --project tests/Tools/Lumyte.Build.Tests/Lumyte.Build.Tests.Integration.csproj --no-build --no-restore
```

These commands run the actual build definitions, not a second fake scheduler.
CI uses the same named targets. Host-specific GPU/Browser/AOT/runtime validation
must run on a suitable provisioned runner; a local CPU smoke is not evidence that
every platform target has passed.

The CI structure/transport tests remain responsible for immutable artifact,
no-product-rebuild, runtime-provisioning and permission boundaries. They are
independent of the removed CLI-option permutation tests.

Changes to shared benchmark, screening and cache algorithms retain direct unit
coverage in Lumyte.Build.Tests. No runner-path file or staged fake executable is
required by those tests.

For source-independent verification, copy a complete category publication outside
the checkout and invoke its `_runner/Test<Category>.proj -target:Test` from another
working directory. See [publication procedure](../docs/testing-category-publication.md).
