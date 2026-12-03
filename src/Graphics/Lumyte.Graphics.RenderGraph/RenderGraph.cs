using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.RenderGraph;

/// <summary>Provides the render-graph entry point over shared graphics pipeline management.</summary>
/// <remarks>Resources and passes share the inherited identity, compiler and recording owner.</remarks>
/// <param name="device">The borrowed graphics device.</param>
/// <param name="name">The diagnostic name.</param>
/// <param name="observer">The optional management observer.</param>
/// <param name="extensions">The optional preparation factories.</param>
public sealed class RenderGraph(IGraphicDevice? device = null, string name = "render-graph", IGraphicsPipelineObserver? observer = null, GraphicsPipelineExtensions? extensions = null)
    : GraphicsPipelineBuilder(device, name, observer, extensions);
