using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Configures whole-recording component selection without capturing drawing commands.</summary>
public sealed class DrawingPipelineBuilder2D
{
    private readonly List<(Predicate<IReadOnlyList<DrawingCommand2D>> Matches, DrawingPipelineComponent2D Component)> _rules = [];

    private readonly List<(Predicate<DrawingCommand2D> Matches, DrawingPipelineComponent2D Component)> _commandRules = [];
    private DrawingPipelineComponent2D _fallback = DrawingPipelineComponents2D.Standard;
    private bool _cacheComponentSelection;

    /// <summary>Connects the standard real preparation, transfer, drawing and layer components.</summary>
    /// <param name="builder">The common stage author.</param>
    /// <param name="input">The recording-local drawing input.</param>
    /// <returns>The logical drawing result.</returns>
    public static GraphicsValue<DrawOutput> Standard(GraphicsPipelineTemplateBuilder builder, GraphicsValue<DrawInput> input) => DrawingPipelineTemplate2D.Declare(builder, input);

    /// <summary>Sets the component used when no selection rule matches.</summary>
    /// <param name="component">The immutable component definition, borrowed while configuring.</param>
    /// <returns>This builder.</returns>
    public DrawingPipelineBuilder2D Use(DrawingPipelineComponent2D component)
    {
        ArgumentNullException.ThrowIfNull(component);
        _fallback = component;
        return this;
    }

    /// <summary>Selects the prepared packet and distance-field renderer in rule order.
    /// Unsupported geometry follows the remaining rules and the configured fallback component.</summary>
    /// <returns>This builder.</returns>
    public DrawingPipelineBuilder2D UsePreparedContent()
        => Select(ContainsPreparedContent, DrawingPipelineComponents2D.PreparedContent);

    /// <summary>Opts into reusing component selection for unchanged retained scene content.</summary>
    /// <remarks>Enable only when every selection predicate depends solely on immutable command attributes.
    /// Captured state must remain constant for the renderer lifetime. Leave disabled for dynamic predicates;
    /// content replacement and node removal invalidate cached results. Immediate recordings are not cached.</remarks>
    /// <param name="enabled">Whether selection is stable for each immutable recording. Disabled by default.</param>
    /// <returns>This builder.</returns>
    public DrawingPipelineBuilder2D CacheComponentSelection(bool enabled = true)
    {
        _cacheComponentSelection = enabled;
        return this;
    }

    /// <summary>Adds an ordered first-match policy over the complete painter-order command list.</summary>
    /// <param name="matches">Examines command kinds and attributes without retaining the recording.</param>
    /// <param name="compose">Constructs actual contract-bearing stages for the entire recording.</param>
    /// <returns>This policy author.</returns>
    public DrawingPipelineBuilder2D Select(Predicate<IReadOnlyList<DrawingCommand2D>> matches, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, IReadOnlyList<DrawingCommand2D>, GraphicsValue<DrawOutput>> compose)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(compose);
        _rules.Add((matches, new DrawingPipelineComponent2D(compose)));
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
        _commandRules.Add((matches, new DrawingPipelineComponent2D(compose)));
        return this;
    }

    /// <summary>Freezes selection rules, but no drawing commands or frame resources.</summary>
    /// <param name="session">The mandatory owner of retained renderer storage.</param>
    /// <returns>An immutable drawing policy host.</returns>
    public DrawingRenderer2D Build(GraphicsPipelineSession session) => new(session, new(_fallback, _rules.ToArray(), _commandRules.ToArray(), _cacheComponentSelection));

    /// <summary>Selects a component for a complete recording; a scene node is one recording.</summary>
    /// <param name="matches">Tests recording attributes without retaining its commands.</param>
    /// <param name="component">The component used by the first matching rule.</param>
    /// <returns>This builder.</returns>
    public DrawingPipelineBuilder2D Select(Predicate<IReadOnlyList<DrawingCommand2D>> matches, DrawingPipelineComponent2D component)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(component);
        _rules.Add((matches, component));
        return this;
    }

    /// <summary>Selects a component for consecutive matching commands, preserving painter order.</summary>
    /// <param name="matches">Tests command attributes.</param>
    /// <param name="component">The component used by the first matching command rule.</param>
    /// <returns>This builder.</returns>
    public DrawingPipelineBuilder2D SelectCommand(Predicate<DrawingCommand2D> matches, DrawingPipelineComponent2D component)
    {
        ArgumentNullException.ThrowIfNull(matches);
        ArgumentNullException.ThrowIfNull(component);
        _commandRules.Add((matches, component));
        return this;
    }

    private static bool ContainsPreparedContent(IReadOnlyList<DrawingCommand2D> commands)
    {
        for (int i = 0; i < commands.Count; i++)
        {
            DrawingCommand2D command = commands[i];
            if (command.State.PreparationGroup is DrawingPacketId2D || command is FillRectCommand2D { Paint.Root: DistanceFieldPaintNode2D })
            {
                return true;
            }
        }

        return false;
    }
}
