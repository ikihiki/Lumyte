using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks compiler contracts on CI hosts without requiring a GPU.</summary>
[Trait("Execution", "Integration")]
public sealed partial class ShaderCompilerTests
{
}
