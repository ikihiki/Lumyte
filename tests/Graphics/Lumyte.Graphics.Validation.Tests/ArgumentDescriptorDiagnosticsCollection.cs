using Xunit;

namespace Lumyte.Graphics.Validation.Tests;

/// <summary>Isolates global Trace listeners from concurrent test execution.</summary>
[CollectionDefinition("Argument descriptor diagnostics", DisableParallelization = true)]
public sealed class ArgumentDescriptorDiagnosticsCollection
{
}
