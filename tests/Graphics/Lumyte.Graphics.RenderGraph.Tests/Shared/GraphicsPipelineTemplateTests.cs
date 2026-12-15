using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Exercises real definition expansion through the single common graphics compiler.</summary>
public sealed partial class GraphicsPipelineTemplateTests
{
    private static TextureDesc Description => new() { Width = 16, Height = 16, Format = TextureFormat.Rgba8Unorm, Usage = TextureUsage.CopySource | TextureUsage.CopyDestination };

    private static BarrierScope Write => new(PipelineStage.Copy, ResourceAccess.CopyWrite);

    private static BarrierScope Read => new(PipelineStage.Copy, ResourceAccess.CopyRead);

    /// <summary>Fails only after insertion has already created its resource and pass declarations.</summary>
    public class ThrowingDeviceProxy : DispatchProxy
    {
        internal int Calls { get; private set; }

        /// <inheritdoc/>
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Calls++;
            throw new InvalidOperationException("Injected declaration-owner failure: " + targetMethod?.Name);
        }
    }

    private sealed class LifetimePayload(Payload payload) : IGraphicsPipelineLifetime
    {
        public void Validate()
        {
        }

        public void Dispose() => payload.Dispose();
    }

    private sealed class RetryPayload(string name, List<string> events, bool failOnce = false) : IDisposable
    {
        private bool _fail = failOnce;

        public void Dispose()
        {
            events.Add(name);
            if (_fail)
            {
                _fail = false;
                throw new InvalidOperationException("retry");
            }
        }
    }

    private sealed class Payload(IGraphicsTexture? texture) : IDisposable
    {
        internal IGraphicsTexture? Texture { get; } = texture;

        internal bool Disposed { get; private set; }

        public void Dispose() => Disposed = true;
    }
}
