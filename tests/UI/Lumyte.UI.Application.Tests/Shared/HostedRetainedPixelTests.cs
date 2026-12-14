using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks retained hosted placements against independently recorded direct GPU pixels.</summary>
public sealed partial class HostedRetainedPixelTests
{
    private sealed class Layer(IGraphicsTexture texture, Rect2D bounds) : UiImageLayerFrame, IUiImageLayerSource, IUiImageLayer
    {
        public object ImageLayerKey => this;

        public override ReadOnlyMemory<DrawingImagePlacement2D> Images { get; } = new DrawingImagePlacement2D[] { new(texture, bounds, bounds) };

        public IUiImageLayer CreateImageLayer(IGraphicDevice device) => this;

        public UiImageLayerFrame Acquire(Matrix3x2 placement) => this;

        public override void Dispose()
        {
        }
    }

    private sealed class Reservation : IDisposable
    {
        internal bool Released { get; private set; }

        public void Dispose() => Released = true;
    }
}
