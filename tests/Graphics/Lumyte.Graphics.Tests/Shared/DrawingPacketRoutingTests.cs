using System.Numerics;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks packet run reuse and bounded reference metadata without GPU execution.</summary>
public sealed partial class DrawingPacketRoutingTests
{
    private sealed class Fixture : IDisposable
    {
        private readonly CpuGraphicsDevice _device = new();
        private readonly DrawingPipelineResources2D _resources;
        private readonly IGraphicsTexture _target;
        private readonly IGraphicsTexture _atlas;
        private readonly IGraphicsTextureView _view;
        private readonly IGraphicsSampler _sampler;
        private readonly DrawingTarget2D _description;
        private readonly GraphicsRendererStorage _owner;
        private bool _disposed;

        internal Fixture()
        {
            _resources = new(_device);
            var description = new TextureDesc { Width = 32, Height = 32, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
            _target = _device.CreateTexture(description);
            _description = new() { Description = description, Image = new(_target, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, ResourceAccess.ColorRead | ResourceAccess.ColorWrite)), LoadOp = AttachmentLoadOp.Load };
            _atlas = _device.CreateTexture(new() { Width = 8, Height = 8, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.Sampled });
            _view = _atlas.CreateView();
            _sampler = _device.CreateSampler(new() { MinFilter = FilterMode.Linear, MagFilter = FilterMode.Linear, MipmapFilter = FilterMode.Nearest, AddressU = AddressMode.ClampToEdge, AddressV = AddressMode.ClampToEdge, LodMaxClamp = 0 });
            _owner = new(Reserve, bytes => Retained -= bytes);
            State = new(_owner, new(DrawingPipelineComponents2D.Standard, [], []));
            Viewport = Scene.AddViewport(Scene.Root, 0, new(0, 0, 32, 32));
            Nodes = [Viewport.Insert(0, Content(), new(0, 0, 4, 4)), Viewport.Insert(1, Content(), new(0, 0, 4, 4))];
            Viewport.SetWorldOffset(Nodes[1], new(2, 1));
        }

        internal DrawingPacketCommandBuffer2D State { get; }

        internal DrawingScene2D Scene { get; } = new();

        internal DrawingViewport2D Viewport { get; }

        internal DrawingNodeId2D[] Nodes { get; }

        internal long Retained { get; private set; }

        internal long Maximum { get; set; } = long.MaxValue;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            State.Dispose();
            _owner.Release();
            Scene.Dispose();
            _resources.Dispose();
            _sampler.Dispose();
            _view.Dispose();
            _atlas.Dispose();
            _target.Dispose();
            _device.Dispose();
        }

        internal DrawList2D Content()
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            var pattern = new ImagePattern2D { View = _view, Source = new(0, 0, 4, 4), PatternToLocal = Matrix3x2.Identity };
            canvas.FillRect(new(0, 0, 4, 4), PaintGraph2D.DistanceField(pattern, 4, PaintGraph2D.Solid(new(1, 0, 0, 0.5f)), DistanceFieldMode2D.Mtsdf, new DistanceFieldDrawOptions2D() { Sampler = _sampler, ImmutableContent = true }));
            return canvas.End();
        }

        internal void Frame()
        {
            using DrawingSceneReadLease2D read = Scene.Borrow();
            using var builder = new GraphicsPipelineBuilder(_device);
            State.Append(builder, new(Scene, ((IDrawingSceneSource2D)read).Entries), _description, _resources, _device.Caps, default);
        }

        private void Reserve(long bytes)
        {
            if (Retained + bytes > Maximum)
            {
                throw GraphicsResidentBudget.Exceeded();
            }

            Retained += bytes;
        }
    }
}
