using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed partial class DrawingPacketCommandBuffer2D
{
    private readonly bool _actualPacketQuads = Environment.GetEnvironmentVariable("LUMYTE_PACKET_QUAD_MODE") != "Aabb";
    private readonly bool _compactDistanceFields = Environment.GetEnvironmentVariable("LUMYTE_DRAWING2D_DISABLE_COMPACT_DISTANCE_FIELDS") != "1";

    private static DistanceFieldRectangleRange2D CompactArguments(Page page, Placement placement, DrawingTarget2D target, IGpuRef<DistanceFieldRectangleRecord2D> records, IGpuRef<DistanceFieldBinding2D> bindings, uint recordOffset, uint end)
    {
        Matrix3x2 forward = placement.Forward, clip = placement.Clip;
        Rect2D bounds = placement.Bounds;
        return new(records, bindings, end, page.Count, new(target.Description.Width, target.Description.Height), target.PixelOrigin, recordOffset, 2)
        {
            PlacementLinear = new(forward.M11, forward.M12, forward.M21, forward.M22),
            PlacementOffset = new(forward.M31, forward.M32, clip.M31, clip.M32),
            ViewportLinear = new(clip.M11, clip.M12, clip.M21, clip.M22),
            ViewportBounds = new(bounds.X, bounds.Y, bounds.X + bounds.Width, bounds.Y + bounds.Height),
        };
    }

    // The outer BatchCohort owns admission, retirement, draw order, and page pins.
    // All placements share three complete buffers. Reserved0 selects a record
    // interval, avoiding per-page descriptor slots and 144-byte stride padding.
    private sealed class CompactBatchResources : IDisposable
    {
        private readonly DrawingPacketCommandBuffer2D _owner;
        private readonly ArgumentTablePlan _plan;
        private readonly Dictionary<Page, uint> _recordOffsets = [];
        private readonly DistanceFieldRectangleRange2D[] _values;
        private readonly List<DrawingPacketRange2D> _owned = [];
        private readonly long _bytes;
        private DrawingPacketBatchBuffer2D<DistanceFieldRectangleRange2D>? _placements;
        private IGpuRef<DistanceFieldRectangleRecord2D>? _recordReference;
        private IGpuRef<DistanceFieldBinding2D>? _bindingReference;
        private IGpuRef<DistanceFieldRectangleRange2D>? _placementReference;
        private bool _budgetReserved;
        private bool _disposed;

        internal CompactBatchResources(DrawingPacketCommandBuffer2D owner, Page[] pages, ShaderArtifact artifact, CancellationToken token)
        {
            _owner = owner;
            _values = new DistanceFieldRectangleRange2D[pages.Length];
            _plan = new(owner._device!) { ReserveBudget = owner.ReserveBatch, ReturnBudget = owner.ReturnBatch };
            try
            {
                Bindings = _plan.CreateShaderResources();
                _plan.ConfigureExecution(Bindings, 1);
                int recordCount = checked(pages.Sum(page => page.Source!.CompactRecords!.Length));
                var recordValues = new DistanceFieldRectangleRecord2D[recordCount];
                var sourceBindings = new List<BatchBinding>();
                var bindingIds = new Dictionary<(IGraphicsTextureView View, IGraphicsSampler Sampler), uint>(BindingIdentityComparer.Instance);
                int offset = 0;
                foreach (Page page in pages)
                {
                    token.ThrowIfCancellationRequested();
                    BatchSource source = page.Source!;
                    _recordOffsets.Add(page, checked((uint)offset));
                    uint[] bindingMap = new uint[source.Bindings.Length];
                    foreach (BatchBinding binding in source.Bindings)
                    {
                        // Integer texture/sampler IDs are compilation-local. Only
                        // resolved native object identity may be shared across pages.
                        if (!bindingIds.TryGetValue((binding.View, binding.Sampler), out uint bindingIndex))
                        {
                            bindingIndex = checked((uint)sourceBindings.Count);
                            bindingIds.Add((binding.View, binding.Sampler), bindingIndex);
                            sourceBindings.Add(binding with { Descriptor = checked((int)bindingIndex) });
                        }

                        bindingMap[binding.Descriptor] = bindingIndex;
                    }

                    foreach (DistanceFieldRectangleRecord2D record in source.CompactRecords!)
                    {
                        Vector4 inverseX = record.InverseX;
                        inverseX.W = BitConverter.UInt32BitsToSingle(bindingMap[BitConverter.SingleToUInt32Bits(inverseX.W)]);
                        recordValues[offset++] = record with { InverseX = inverseX };
                    }
                }

                var bindingValues = new DistanceFieldBinding2D[sourceBindings.Count];
                DeviceCaps caps = owner._device!.Caps;
                ValidateCapacity(caps, (ulong)recordValues.Length, 144);
                ValidateCapacity(caps, (ulong)bindingValues.Length, 32);
                ValidateCapacity(caps, (ulong)_values.Length, 128);
                _bytes = checked(1024L + (((recordValues.Length * 144L) + (bindingValues.Length * 32L) + (_values.Length * 128L)) * 2)
                    + (pages.Length * 384L) + (recordValues.Length * 144L) + (bindingValues.Length * 128L));
                owner.ReserveBatch(_bytes);
                _budgetReserved = true;
                var records = new DrawingPacketBatchBuffer2D<DistanceFieldRectangleRecord2D>(owner._device, artifact, (ulong)recordValues.Length, upload => upload.CopyFrom(recordValues));
                _owned.Add(records);
                var bindings = new DrawingPacketBatchBuffer2D<DistanceFieldBinding2D>(owner._device, artifact, (ulong)bindingValues.Length, upload => upload.CopyFrom(bindingValues));
                _owned.Add(bindings);
                _placements = new(owner._device, artifact, (ulong)_values.Length, upload => upload.CopyFrom(_values.AsSpan(0, Count)));
                _owned.Add(_placements);
                Bindings.RegisterBuffer(records.Data.SliceElements(0, records.Data.Count), value => _recordReference = value);
                Bindings.RegisterBuffer(bindings.Data.SliceElements(0, bindings.Data.Count), value => _bindingReference = value);
                Bindings.RegisterBuffer(_placements.Data.SliceElements(0, _placements.Data.Count), value => _placementReference = value);
                foreach (BatchBinding source in sourceBindings)
                {
                    int descriptor = source.Descriptor;
                    Bindings.RegisterTexture(source.View, value => bindingValues[descriptor] = bindingValues[descriptor] with { Texture = value });
                    Bindings.RegisterSampler(source.Sampler, value => bindingValues[descriptor] = bindingValues[descriptor] with { Sampler = value });
                }

                _plan.MaterializeResources([Bindings], token);
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        internal ShaderResources Bindings { get; }

        internal IEnumerable<DrawingPacketRange2D> Streams => _owned;

        internal int Count { get; private set; }

        internal bool CanAppend => Count < _values.Length;

        public void Dispose()
        {
            if (!_disposed)
            {
                _plan.Dispose();
                foreach (DrawingPacketRange2D buffer in _owned)
                {
                    buffer.Dispose();
                }

                if (_budgetReserved)
                {
                    _owner.ReturnBatch(_bytes);
                    _budgetReserved = false;
                }

                _disposed = true;
            }
        }

        internal void Begin()
        {
            Count = 0;
            _placements!.Resident = false;
            _placements.Recorded = false;
        }

        internal void Append(Page page, Placement placement, DrawingTarget2D target, uint end)
            => _values[Count++] = CompactArguments(page, placement, target, _recordReference!, _bindingReference!, _recordOffsets[page], end);

        internal void Draw(IRenderEncoder encoder, PacketDraw draw)
        {
            var arguments = new DistanceFieldRectangleBatch2D(_placementReference!, draw.First, draw.Count, draw.Records)
            {
                Reserved = _owner._actualPacketQuads ? 1u : 0u,
            };
            Bindings.Draw(encoder, in arguments, 6, draw.Records);
        }

        private static void ValidateCapacity(DeviceCaps caps, ulong count, ulong stride)
        {
            ulong maximum = Math.Min(caps.MaxBufferSize, Math.Min(caps.MaxStorageBufferBindingSize, caps.ArgumentTableBindingLimits.MaximumBufferRangeBytes));
            ulong alignment = Math.Max(1, caps.ArgumentTableBindingLimits.BufferRangeSizeAlignment);
            if (count == 0 || count > uint.MaxValue || count > maximum / stride || (count * stride) % alignment != 0)
            {
                throw new NotSupportedException("A compact distance-field cohort exceeds the device buffer binding capacity.");
            }
        }

        private sealed class BindingIdentityComparer : IEqualityComparer<(IGraphicsTextureView View, IGraphicsSampler Sampler)>
        {
            internal static BindingIdentityComparer Instance { get; } = new();

            public bool Equals((IGraphicsTextureView View, IGraphicsSampler Sampler) x, (IGraphicsTextureView View, IGraphicsSampler Sampler) y)
                => ReferenceEquals(x.View, y.View) && ReferenceEquals(x.Sampler, y.Sampler);

            public int GetHashCode((IGraphicsTextureView View, IGraphicsSampler Sampler) value)
                => HashCode.Combine(RuntimeHelpers.GetHashCode(value.View), RuntimeHelpers.GetHashCode(value.Sampler));
        }
    }
}
