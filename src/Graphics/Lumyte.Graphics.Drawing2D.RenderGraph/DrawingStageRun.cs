using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingStageRun(DrawInput input, object[] logical, int referenceCount, DeviceCaps caps)
{
    internal DrawInput Input { get; } = input;

    internal object[] Logical { get; } = logical;

    internal object?[] References { get; } = new object?[referenceCount];

    internal Dictionary<SamplerDesc, IGpuRef<IGraphicsSampler>> Samplers { get; } = [];

    internal IGraphicsPipeline[] Pipelines { get; set; } = [];

    internal DrawingStageRun[] Pages { get; set; } = [];

    internal DrawingStageRun? Parent { get; init; }

    internal DeviceCaps Caps { get; } = caps;

    internal T Value<T>(int index) => (T)Logical[index];

    internal IGpuRef<T> Reference<T>(int index) => (IGpuRef<T>)References[index]!;
}
