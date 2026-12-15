using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Tests;

/// <summary>Checks stable selection caching and dynamic predicate compatibility without native rendering.</summary>
public sealed partial class DrawingSceneSelectionTests
{
    private static DrawList2D Content()
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        for (int i = 0; i < 3; i++)
        {
            canvas.FillRect(new(i, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        }

        return canvas.End();
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CpuGraphicsDevice _device = new();
        private readonly DrawingPipelineResources2D _resources;
        private readonly IGraphicsTexture _target;
        private readonly DrawingTarget2D _description;
        private readonly GraphicsRendererStorage _owner;
        private readonly DrawingComponentSceneState2D _state;
        private bool _disposed;

        internal Fixture(bool cache, bool whole = false)
        {
            _resources = new(_device);
            var description = new TextureDesc { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment };
            _target = _device.CreateTexture(description);
            _description = new() { Description = description, Image = new(_target, TextureState.Undefined, default), LoadOp = AttachmentLoadOp.Load };
            _owner = new(Reserve, bytes => Retained -= bytes);
            var a = new DrawingPipelineComponent2D(_ => new Capture("A", Draws, Entries));
            var b = new DrawingPipelineComponent2D(_ => new Capture("B", Draws, Entries));
            DrawingComponentPolicy2D policy = whole
                ? new DrawingComponentPolicy2D(b, [(MatchWhole, a)], [], cache)
                : new DrawingComponentPolicy2D(b, [], [(MatchCommand, a)], cache);
            _state = new(_owner, policy);
        }

        internal List<string> Draws { get; } = [];

        internal List<DrawingSceneEntry2D> Entries { get; } = [];

        internal long RoutingBuilds => _state.RoutingBuildCount;

        internal int Selected { get; private set; }

        internal long Retained { get; private set; }

        internal bool Match { get; set; } = true;

        internal long Maximum { get; set; } = long.MaxValue;

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _state.Dispose();
            _owner.Release();
            _resources.Dispose();
            _target.Dispose();
            _device.Dispose();
        }

        internal void Append(DrawingScene2D scene, Predicate<DrawingSceneEntry2D>? select = null)
        {
            Draws.Clear();
            Entries.Clear();
            using DrawingSceneReadLease2D read = scene.Borrow();
            using var builder = new GraphicsPipelineBuilder(_device);
            _state.Append(builder, new(scene, ((IDrawingSceneSource2D)read).Entries), _description, _resources, _device.Caps, default, select);
        }

        private void Reserve(long bytes)
        {
            if (Retained + bytes > Maximum)
            {
                throw GraphicsResidentBudget.Exceeded();
            }

            Retained += bytes;
        }

        private bool MatchWhole(IReadOnlyList<DrawingCommand2D> commands)
        {
            Selected++;
            return Match;
        }

        private bool MatchCommand(DrawingCommand2D command)
        {
            Selected++;
            return Match && ((FillRectCommand2D)command).Rect.X % 2 == 0;
        }
    }

    private sealed class Capture(string name, List<string> draws, List<DrawingSceneEntry2D> entries) : IDrawingSceneComponentState2D
    {
        public void Append(GraphicsPipelineBuilder builder, DrawingComponentScene2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps caps, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
        {
            foreach (DrawingSceneEntry2D entry in source.Entries.Where(entry => entry.Visible && (select is null || select(entry))))
            {
                entries.Add(entry);
                foreach (FillRectCommand2D command in entry.Content.Commands.Cast<FillRectCommand2D>())
                {
                    draws.Add(name + command.Rect.X);
                }
            }
        }

        public void Recorded(IGraphicsCommandBuffer commands)
        {
        }

        public bool Complete(IGraphicsCommandBuffer commands) => true;

        public void Dispose()
        {
        }
    }
}
