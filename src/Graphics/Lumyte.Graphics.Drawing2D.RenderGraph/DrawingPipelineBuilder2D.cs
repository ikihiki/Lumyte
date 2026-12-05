using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Configures whole-recording component selection without capturing drawing commands.</summary>
public sealed class DrawingPipelineBuilder2D
{
    private readonly List<(Predicate<IReadOnlyList<DrawingCommand2D>> Matches, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> Compose)> _rules = [];

    private readonly List<(Predicate<DrawingCommand2D> Matches, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> Compose)> _commandRules = [];

    /// <summary>Connects the standard real preparation, transfer, drawing and layer components.</summary>
    /// <param name="builder">The common stage author.</param>
    /// <param name="input">The recording-local drawing input.</param>
    /// <returns>The logical drawing result.</returns>
    public static GraphicsValue<DrawOutput> Standard(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input) => DrawingPipelineTemplate2D.Declare(builder, input);

    /// <summary>Adds an ordered first-match policy over the complete painter-order command list.</summary>
    /// <param name="matches">Examines command kinds and attributes without retaining the recording.</param>
    /// <param name="compose">Constructs actual contract-bearing stages for the entire recording.</param>
    /// <returns>This policy author.</returns>
    public DrawingPipelineBuilder2D Select(Predicate<IReadOnlyList<DrawingCommand2D>> matches, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> compose)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(compose);
        _rules.Add((matches, compose));
        return this;
    }

    /// <summary>Selects actual components for consecutive matching command runs without crossing structural boundaries.</summary>
    /// <param name="matches">Matches command kind or attributes in painter order.</param>
    /// <param name="compose">Constructs actual typed components for a matching run.</param>
    /// <returns>This policy author.</returns>
    public DrawingPipelineBuilder2D SelectCommand(Predicate<DrawingCommand2D> matches, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> compose)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(compose);
        _commandRules.Add((matches, compose));
        return this;
    }

    /// <summary>Freezes selection rules, but no drawing commands or frame resources.</summary>
    /// <param name="capabilities">The device capability schema.</param>
    /// <returns>An immutable drawing policy host.</returns>
    public DrawingRenderer2D Build(DeviceCaps capabilities) => new(capabilities, _rules.ToArray(), _commandRules.ToArray());
}
