namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>A reusable CPU recording of drawing, layers and effect callbacks.</summary>
public sealed class RenderGraphDrawList2D
{
    internal RenderGraphDrawList2D(DrawList2D commands)
    {
        Commands = commands;
    }

    /// <summary>Gets a value indicating whether this recording requires the explicit legacy callback adapter.</summary>
    public bool HasCallbackEffects => Commands.Commands.Any(command => command is BeginLayerCommand2D { Options.Effects: not null } or DrawBackdropEffectCommand2D { Options.Effects: not null });

    internal DrawList2D Commands { get; }
}
