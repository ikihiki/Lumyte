using Lumyte.Graphics.Abstractions;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks one resource owner is shared internally without public program or pipeline leases.</summary>
public sealed partial class DrawingResourceLifetimeTests
{
    private static async Task PrepareAsync(Renderer2D renderer, CancellationToken cancellationToken = default)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 1, 1), new SRgba<float>(1, 0, 0, 1));
        using var texture = new DispatchTexture();
        using IGraphicsTextureView view = texture.CreateView();
        using PreparedDraw2D prepared = await renderer.PrepareAsync(canvas.End(), new() { View = view }, cancellationToken);
    }

    private sealed class Pipeline : IGraphicsPipeline
    {
        public GraphicsPipelineDesc Desc { get; } = new() { VertexShader = new Shader(), FragmentShader = new Shader() };

        public void Dispose() => throw new InvalidOperationException("Borrowed pipelines are returned through their supplied owner.");
    }

    private sealed class Shader : IGraphicsShader
    {
        public ShaderArtifact Artifact => DrawingShaders2D.Fragment;

        public void Dispose() => throw new NotSupportedException();
    }

    private sealed class TrackedShader(ShaderArtifact artifact) : IGraphicsShader
    {
        public ShaderArtifact Artifact { get; } = artifact;

        internal int Disposals { get; private set; }

        public void Dispose() => Disposals++;
    }

    private sealed class Owner : IDisposable
    {
        internal int Disposals { get; private set; }

        internal bool FailOnce { get; init; }

        private bool Failed { get; set; }

        public void Dispose()
        {
            if (FailOnce && !Failed)
            {
                Failed = true;
                throw new InvalidOperationException("Retry cleanup.");
            }

            Disposals++;
        }
    }
}
