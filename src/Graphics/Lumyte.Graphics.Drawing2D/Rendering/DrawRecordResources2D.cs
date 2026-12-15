using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed class DrawRecordResources2D(IGraphicDevice device, long poolBudget) : IDisposable
{
    private readonly List<IDisposable> _owned = [];
    private readonly Dictionary<int, IGraphicsPipeline> _pipelines = [];

    internal DrawNumericPool2D NumericPool { get; } = new(device, poolBudget);

    public void Dispose()
    {
        NumericPool.Dispose();
        while (_owned.Count != 0)
        {
            _owned[^1].Dispose();
            _owned.RemoveAt(_owned.Count - 1);
        }
    }

    internal static int SelectPipelineMode(int mode, int paintClosureBound) => mode == 0 ? paintClosureBound <= 8 ? 12 : paintClosureBound <= 16 ? 13 : 0
        : mode == 2 ? paintClosureBound <= 8 ? 6 : paintClosureBound <= 16 ? 7 : 2 : mode;

    internal static bool CanUseImageOpacity(IReadOnlyList<DrawRecord2D> records, IReadOnlyList<DrawDirectoryEntry2D> paints, IReadOnlyList<Vector4> numeric)
    {
        if (records.Count == 0)
        {
            return false;
        }

        foreach (DrawRecord2D record in records)
        {
            if (record.Kind is not (1 or 9) || record.PaintId >= paints.Count)
            {
                return false;
            }

            DrawDirectoryEntry2D root = paints[(int)record.PaintId];
            if (root.Kind == 6)
            {
                if (root.PayloadOffset16 >= numeric.Count)
                {
                    return false;
                }

                uint child = BitConverter.SingleToUInt32Bits(numeric[(int)root.PayloadOffset16].X);
                if (child >= paints.Count)
                {
                    return false;
                }

                root = paints[(int)child];
            }

            if (root.Kind is not (1 or 5))
            {
                return false;
            }
        }

        return true;
    }

    internal static bool CanInstance<TMetadata>(DeviceCaps caps)
        => caps.SupportsOrderedInstanceBlending && (typeof(TMetadata) == typeof(DrawBasicMetadata2D) || caps.SupportsNonUniformTextureIndexing);

    internal IGraphicsPipeline GetPipeline(int mode)
    {
        if (_pipelines.TryGetValue(mode, out IGraphicsPipeline? existing))
        {
            return existing;
        }

        string variant = mode switch { 0 => "-basic", 1 => "-mask", 2 => "-image", 4 => "-solid", 6 => "-image-small", 7 => "-image-medium", 8 => "-leaf", 9 => "-stroke", 10 => "-glyph", 12 => "-basic-small", 13 => "-basic-medium", 15 => "-image-opacity", _ => string.Empty };
        string name = mode == 11 ? "distance-field-rect-batch" : "draw-records" + variant;
        IGraphicsShader vertex = Own(device.CreateShader(DrawingShaders2D.Get(name + "-vertex")));
        IGraphicsShader fragment = Own(device.CreateShader(DrawingShaders2D.Get(name + "-fragment")));
        if (mode == 11)
        {
            DistanceFieldRectangleAbi2D.Validate(vertex.Artifact, device.Caps);
            DistanceFieldRectangleAbi2D.Validate(fragment.Artifact, device.Caps);
        }
        else
        {
            DrawRecordAbi2D.Validate(vertex.Artifact, device.Caps, mode);
            DrawRecordAbi2D.Validate(fragment.Artifact, device.Caps, mode);
        }

        IGraphicsPipeline pipeline = Own(device.CreateGraphicsPipeline(new() { VertexShader = vertex, FragmentShader = fragment }));
        _pipelines.Add(mode, pipeline);
        return pipeline;
    }

    private T Own<T>(T value)
        where T : IDisposable
    {
        _owned.Add(value);
        return value;
    }
}
