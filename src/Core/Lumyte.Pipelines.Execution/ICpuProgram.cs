using Lumyte.Execution;

namespace Lumyte.Pipelines.Execution;

/// <summary>Private module registration for a compiled typed CPU program.</summary>
internal interface ICpuProgram
{
    /// <summary>Declares private CPU endpoints.</summary>
    /// <param name="builder">The module declaration authority.</param>
    /// <param name="prefix">The collision-free numeric program prefix.</param>
    void Declare(ModuleBuilder builder, string prefix);
}
