using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.ImageEffects;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

internal sealed class DrawingComponentPolicy2D(
    DrawingPipelineComponent2D fallback,
    (Predicate<IReadOnlyList<DrawingCommand2D>> Matches, DrawingPipelineComponent2D Component)[] rules,
    (Predicate<DrawingCommand2D> Matches, DrawingPipelineComponent2D Component)[] commandRules,
    bool cacheComponentSelection = false)
{
    private readonly bool _hasNative = fallback.RequiresSceneAdmission || rules.Any(rule => rule.Component.RequiresSceneAdmission) || commandRules.Any(rule => rule.Component.RequiresSceneAdmission);

    internal bool CacheComponentSelection => cacheComponentSelection;

    internal bool IsUniform => rules.Length == 0 && commandRules.Length == 0;

    internal DrawingPipelineComponent2D Fallback => fallback;

    internal DrawingComponentPolicy2D Excluding(DrawingPipelineComponent2D component)
        => new(ReferenceEquals(fallback, component) ? DrawingPipelineComponents2D.Standard : fallback, rules.Where(rule => !ReferenceEquals(rule.Component, component)).ToArray(), commandRules.Where(rule => !ReferenceEquals(rule.Component, component)).ToArray(), cacheComponentSelection);

    internal IReadOnlyList<Run> Select(IReadOnlyList<DrawingCommand2D> commands)
    {
        foreach ((Predicate<IReadOnlyList<DrawingCommand2D>> Matches, DrawingPipelineComponent2D Component) rule in rules)
        {
            if (rule.Matches(commands))
            {
                return [new(rule.Component, 0, commands.Count)];
            }
        }

        if (commandRules.Length == 0 || commands.Count == 0)
        {
            return [new(fallback, 0, commands.Count)];
        }

        var runs = new List<Run>();
        var occurrences = new Dictionary<DrawingPipelineComponent2D, int>();
        for (int first = 0; first < commands.Count;)
        {
            DrawingPipelineComponent2D component = SelectCommand(commands[first]);
            int end = first + 1;
            while (end < commands.Count && ReferenceEquals(SelectCommand(commands[end]), component))
            {
                end++;
            }

            int occurrence = occurrences.GetValueOrDefault(component);
            occurrences[component] = occurrence + 1;
            runs.Add(new(component, first, end - first, occurrence));
            first = end;
        }

        return runs;
    }

    internal void AppendScene(GraphicsPipelineBuilder builder, DrawingSceneReadLease2D source, DrawingTarget2D target, DrawingPipelineResources2D resources, DeviceCaps capabilities, CancellationToken token, Predicate<DrawingSceneEntry2D>? select = null)
    {
        GraphicsRendererStorage owner = builder.RendererStorage ?? throw new InvalidOperationException("Scene components require renderer-owned session execution.");
        if (owner.RetainedState is not DrawingComponentSceneState2D state)
        {
            state = new(owner, this);
            owner.RetainedState = state;
        }

        state.Append(builder, new(source.Scene, ((IDrawingSceneSource2D)source).Entries), target, resources, capabilities, token, select);
    }

    internal void AppendImmediate(GraphicsPipelineBuilder builder, DrawList2D commands, RenderGraphDrawList2D? layers, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? shaders, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput, DeviceCaps capabilities, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(commands);
        ArgumentNullException.ThrowIfNull(target);
        ArgumentNullException.ThrowIfNull(resources);
        token.ThrowIfCancellationRequested();
        IReadOnlyList<DrawingCommand2D> snapshot = Array.AsReadOnly(commands.Commands.ToArray());
        if (_hasNative && layers is null && imageInput is null && !snapshot.Any(command => command is DrawEffectImageCommand2D)
            && Select(snapshot).Any(run => run.Component.RequiresSceneAdmission))
        {
            if (!builder.SessionOwned)
            {
                throw new NotSupportedException("Native scene components require GraphicsPipelineSession.ExecuteAsync.");
            }

            DrawingRecordCompiler2D.ValidateTarget(target);
            resources.ValidateDevice(builder.Device!);
            var temporary = new DrawingTemporaryScene2D(commands);
            builder.Retain(temporary);
            AppendScene(builder, temporary.Read, target, resources, capabilities, token);
            return;
        }

        AppendTemplate(builder, commands, snapshot, layers, target, resources, shaders, imageInput, capabilities, token);
    }

    private DrawingPipelineComponent2D SelectCommand(DrawingCommand2D command)
    {
        foreach ((Predicate<DrawingCommand2D> Matches, DrawingPipelineComponent2D Component) rule in commandRules)
        {
            if (rule.Matches(command))
            {
                return rule.Component;
            }
        }

        return fallback;
    }

    private void AppendTemplate(GraphicsPipelineBuilder pipeline, DrawList2D commands, IReadOnlyList<DrawingCommand2D> snapshot, RenderGraphDrawList2D? layers, DrawingTarget2D target, DrawingPipelineResources2D resources, ImageEffectShaders? shaders, Func<IGraphicsTextureView, DrawingTextureInput2D>? imageInput, DeviceCaps capabilities, CancellationToken token)
    {
        DrawingPipelineComponent2D component = fallback;
        bool selectedWhole = false;
        foreach ((Predicate<IReadOnlyList<DrawingCommand2D>> Matches, DrawingPipelineComponent2D Component) rule in rules)
        {
            if (rule.Matches(snapshot))
            {
                component = rule.Component;
                selectedWhole = true;
                break;
            }
        }

        var composers = new Dictionary<DrawingPipelineComponent2D, Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>>();
        Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> Composer(DrawingPipelineComponent2D part)
        {
            if (!composers.TryGetValue(part, out Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>>? compose))
            {
                compose = (author, input) => part.Compose(author, input, snapshot);
                composers.Add(part, compose);
            }

            return compose;
        }

        var images = new List<DrawingTextureInput2D>();
        void Image(int slot, IGraphicsTextureView view) => images.Add(imageInput is null ? new(view.Texture, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader | PipelineStage.ComputeShader, ResourceAccess.ShaderRead)) : imageInput(view));
        Func<GraphicsPipelineTemplateBuilder, GraphicsValue<DrawInput>, GraphicsValue<DrawOutput>> compose = Composer(component);
        GraphicsInputStage<DrawingFrameInput2D, DrawInput> input;
        if (snapshot.Count == 1 && snapshot[0] is DrawEffectImageCommand2D imageCommand)
        {
            DrawingPipelineExtensions.ValidateInput(pipeline, imageCommand.Image);
            input = DrawingStages.ImageInputStage(imageCommand.Image, target);
            images.AddRange(Enumerable.Repeat(new DrawingTextureInput2D(imageCommand.Image.Texture), 3));
            if (commandRules.Length != 0 && !selectedWhole)
            {
                compose = Composer(SelectCommand(imageCommand));
            }
        }
        else
        {
            input = commandRules.Length != 0 && !selectedWhole
                ? DrawingStages.InputStage(layers ?? new RenderGraphDrawList2D(commands), target, capabilities, token, Image, command => Composer(SelectCommand(command)))
                : layers is null
                ? DrawingStages.InputStage(commands, target, capabilities, token, Image)
                : DrawingStages.InputStage(layers, target, capabilities, token, Image);
        }

        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsValue<DrawOutput> output = compose(author, author.Input(input));
        using GraphicsPipelineTemplate<DrawingFrameInput2D, DrawOutput> template = author.Compile<DrawingFrameInput2D, DrawOutput>(output);
        pipeline.Invoke(template, new DrawingFrameInput2D(target.Image, images, resources, shaders), target.Image.Linked is { IsTransient: true } ? GraphicsOutputSelection.None : GraphicsOutputSelection.All);
    }

    internal readonly record struct Run(DrawingPipelineComponent2D Component, int First, int Count, int Occurrence = 0);
}
