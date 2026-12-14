using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>CPU checks for whole-draw partition selection and physical binding budgets.</summary>
public sealed partial class ArgumentPartitionTests
{
    private static ProfilingDevice Device(ArgumentTableBindingLimits limits, ShaderTarget target = ShaderTarget.SpirV) => new()
    {
        Caps = new() { ShaderTarget = target, MaxBufferSize = 1UL << 30, ArgumentTableBindingLimits = limits },
    };
}
