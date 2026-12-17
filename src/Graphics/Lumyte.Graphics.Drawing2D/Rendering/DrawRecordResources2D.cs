using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D;

internal sealed class DrawRecordResources2D(IGraphicDevice device, long poolBudget) : IDisposable
{
    private readonly List<IDisposable> _owned = [];
    private readonly Dictionary<(int Mode, bool MaskLeaf), IGraphicsPipeline> _pipelines = [];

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

    internal static bool CanUseImageGraph(IReadOnlyList<DrawRecord2D> records, IReadOnlyList<DrawDirectoryEntry2D> paints, IReadOnlyList<Vector4> numeric)
    {
        if (records.Count == 0)
        {
            return false;
        }

        var visited = new HashSet<uint>();
        var pending = new Stack<uint>();
        foreach (DrawRecord2D record in records)
        {
            if (record.Kind is not (1 or 2 or 3 or 9))
            {
                return false;
            }

            visited.Clear();
            pending.Clear();
            pending.Push(record.PaintId);
            while (pending.TryPop(out uint id))
            {
                if (id == 0 || !visited.Add(id))
                {
                    continue;
                }

                if (id >= paints.Count || visited.Count > 7)
                {
                    return false;
                }

                DrawDirectoryEntry2D entry = paints[(int)id];
                if (entry.Kind is 1 or 5)
                {
                    continue;
                }

                if (entry.Kind is not (6 or 7 or 8) || entry.PayloadOffset16 >= numeric.Count)
                {
                    return false;
                }

                Vector4 cell = numeric[(int)entry.PayloadOffset16];
                uint first = BitConverter.SingleToUInt32Bits(cell.X);
                uint second = entry.Kind == 7 ? BitConverter.SingleToUInt32Bits(cell.Y) : 0;
                if (first >= id || second >= id)
                {
                    return false;
                }

                pending.Push(first);
                if (second != 0)
                {
                    pending.Push(second);
                }
            }
        }

        return true;
    }

    // Only the WGSL artifact is built. Complex clips, meshes and non-solid
    // paints still require the full leaf shader.
    internal static bool CanUseSolidPath(DeviceCaps caps, IReadOnlyList<DrawRecord2D> records, IReadOnlyList<DrawDirectoryEntry2D> paints) =>
        caps.ShaderTarget == ShaderTarget.Wgsl && paints.All(paint => paint.Kind <= 1)
            && records.All(record => record.ClipId == 0 && record.Kind is 1 or 2 or 3 or 4 or 9);

    internal static bool CanInstance<TMetadata>(DeviceCaps caps)
        => caps.SupportsOrderedInstanceBlending && (typeof(TMetadata) == typeof(DrawBasicMetadata2D) || caps.SupportsNonUniformTextureIndexing);

    // The general mask shader includes the full paint-graph stack. Avoid compiling
    // it for leaves on browser WGSL (SwiftShader can exceed its LLVM stack limit).
    internal static bool CanUseMaskLeaf(DeviceCaps caps, int mode, IReadOnlyList<DrawDirectoryEntry2D> paints) =>
        mode == 1 && caps.ShaderTarget == ShaderTarget.Wgsl && paints.All(paint => paint.Kind <= 5);

    internal IGraphicsPipeline GetPipeline(int mode, IReadOnlyList<DrawDirectoryEntry2D>? paints = null)
    {
        bool maskLeaf = OperatingSystem.IsBrowser() && paints is not null && CanUseMaskLeaf(device.Caps, mode, paints);
        if (_pipelines.TryGetValue((mode, maskLeaf), out IGraphicsPipeline? existing))
        {
            return existing;
        }

        string variant = mode switch { 0 => "-basic", 1 => "-mask", 2 => "-image", 4 => "-solid", 6 => "-image-small", 7 => "-image-medium", 8 => "-leaf", 9 => "-stroke", 10 => "-glyph", 12 => "-basic-small", 13 => "-basic-medium", 15 => "-image-opacity", 16 => "-image-graph", 17 => "-solid-path", _ => string.Empty };
        string name = mode == 11 ? "distance-field-rect-batch" : "draw-records" + variant;
        IGraphicsShader vertex = Own(device.CreateShader(DrawingShaders2D.Get(name + "-vertex")));
        IGraphicsShader fragment = Own(device.CreateShader(DrawingShaders2D.Get(name + (maskLeaf ? "-leaf-fragment" : "-fragment"))));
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
        _pipelines.Add((mode, maskLeaf), pipeline);
        return pipeline;
    }

    private T Own<T>(T value)
        where T : IDisposable
    {
        _owned.Add(value);
        return value;
    }
}
