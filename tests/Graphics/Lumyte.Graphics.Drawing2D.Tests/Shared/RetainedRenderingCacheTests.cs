using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks frame-owned returns and retryable cleanup of bounded compiled assets.</summary>
public sealed partial class RetainedRenderingCacheTests
{
    private static RetainedDrawingCache2D.Key Key() => new([], Matrix3x2.Identity, [], 64, 64, TextureFormat.Rgba8Srgb, 1);

    private sealed class Batch : IRetainedCommandBatch2D, IRetainedMemory2D
    {
        public bool HasStableOwners { get; init; }

        public long EstimatedBytes => Bytes;

        internal long Bytes { get; set; } = 16;

        internal object? Owner { get; set; }

        internal Dictionary<object, long>? LastOwners { get; private set; }

        internal int AccountCalls { get; private set; }

        internal Action? AfterAccount { get; set; }

        internal int Disposals { get; private set; }

        internal object? SharedOwner { get; init; }

        internal int FailuresRemaining { get; set; }

        public void AccountMemory(Dictionary<object, long> owners)
        {
            LastOwners = owners;
            AccountCalls++;
            owners.TryAdd(Owner ?? SharedOwner ?? this, EstimatedBytes);
            AfterAccount?.Invoke();
        }

        public void DeclareResources(IDrawingResourceDeclarations2D resources)
        {
        }

        public void Record(IGraphicsCommandBuffer commands, IGraphicsTextureView target)
        {
        }

        public void RecordRetained(IGraphicsCommandBuffer commands, IGraphicsTextureView target, bool resident)
        {
        }

        public void Dispose()
        {
            Disposals++;
            if (FailuresRemaining > 0)
            {
                FailuresRemaining--;
                throw new InvalidOperationException("Injected resource disposal failure.");
            }
        }
    }
}
