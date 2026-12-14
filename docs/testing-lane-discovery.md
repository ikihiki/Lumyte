# Test category discovery

Tests are collected by `tests/Categories/TestCpu.proj`, `TestIntegration.proj` and `TestGpu.proj`. Their shared MSBuild glob selects conventional test project names in the canonical solution, with host-platform exclusions. Adding a test project needs ordinary solution registration, not a test JSON entry or a second class/project catalog.

- `*.Tests`: CPU by default; mixed assemblies use Execution traits.
- `*.Integration.Tests`: Integration by default.
- `*.Gpu.Tests` / `*.GpuTests`: GPU by default.

Executable smoke programs are not named test projects. CPU excludes dedicated Integration/GPU project names. Within mixed assemblies, Integration and Gpu traits remain exclusive from CPU. This retains existing native/compiler/process boundaries without reintroducing a hand-maintained classification file.

Each category project publishes its selected assemblies into independent dependency/content directories and generates `projects.txt`. The inventory is a publication result, never an edited registry. The included `_runner` executes only these outputs using ordinary VSTest discovery. Empty nonmatching lanes are normal; missing published DLLs and test failures still fail explicitly.

See [published categories](testing-category-publication.md) for publication, transport and detached execution commands. Source-text inspection tests have been removed rather than given access to a producer checkout. Fonts, frozen expected-value data and helper executables are publication assets.
