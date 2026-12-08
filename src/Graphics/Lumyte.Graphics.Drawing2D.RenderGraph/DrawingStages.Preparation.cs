using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Provides ordinary typed preparation components.</summary>
public static partial class DrawingStages
{
    private static readonly ConditionalWeakTable<GraphicsShape<GeometryDraw>, DrawingStageShape<GeometryDraw>> _geometrySchemas = new();
    private static readonly ConditionalWeakTable<GraphicsShape<ReferencedDraw>, DrawingStageShape<ReferencedDraw>> _referenceSchemas = new();
    private static readonly ConditionalWeakTable<GraphicsShape<PreparedDraw>, DrawingStageShape<PreparedDraw>> _preparedSchemas = new();

    /// <summary>Gets a factory declaring fixed geometry buffers and retaining this run's shader service.</summary>
    public static GraphicsCpuStageFactory<DrawInput, GeometryDraw> BuildGeometry { get; } = new(shape =>
    {
        if (!_inputSchemas.TryGetValue(shape, out InputSchema? input))
        {
            throw new ArgumentException("Geometry requires a builtin drawing input schema.", nameof(shape));
        }

        DrawingProgramLayout program = input.Composite is null ? new DrawingProgramLayout(input.Definition) : new DrawingProgramLayout(input.Definition, input.Composite);
        var output = new DrawingStageShape<GeometryDraw>(program, value => value.Run);
        GraphicsResourceOrigin[] origins = program.Resources.Select((resource, index) => new GraphicsResourceOrigin(output.Fields[index], index < input.Fields.Length ? GraphicsResourceSource.Field(input.Fields[index]) : GraphicsResourceSource.Allocation(resource.Descriptor))).ToArray();
        var contract = new GraphicsStageContract<DrawInput, GeometryDraw>(shape, output.Shape, origins, [], GraphicsStageEffects.None);
        _geometrySchemas.Add(output.Shape, output);
        return new(contract, (context, value) =>
        {
            object[] logical = new object[program.Resources.Length];
            logical[0] = value.Target;
            for (int index = 1; index < input.Fields.Length; index++)
            {
                logical[index] = value.Images[index - 1];
            }

            for (int index = input.Fields.Length; index < logical.Length; index++)
            {
                logical[index] = program.Resources[index].Output<GeometryDraw>(context, output.Fields[index]);
            }

            var run = new DrawingStageRun(value, logical, logical.Length);
            value.Resources.ValidateDevice(context.ExecutionDevice);
            SessionSignature native = default;
            if (context.HasSession)
            {
                using var signature = new SessionSignatureBuilder("drawing2d.native/v1");
                signature.AddReference(value.Resources);
                native = signature.Finish();
            }

            context.AcquireNative(native, 0, () => value.Resources.Retain(context.ExecutionDevice), context.Own);
            run.ShaderTarget = context.ExecutionDevice.Caps.ShaderTarget;
            run.Pipelines = program.Composite is null ? program.Pages.Select(page => value.Resources.Pipeline(page.Mode)).ToArray() : [value.Resources.RootPipeline];
            if (program.Group is { } group)
            {
                run.Pages = group.Programs.Select((page, index) =>
                {
                    object[] pageLogical = group.Mappings[index].Select(slot => logical[slot]).ToArray();
                    var pageInput = new DrawInput(value.Target, pageLogical.Skip(1).Take(page.Definition.Textures.Count).Cast<GraphicsResourceValue<IGraphicsTexture>>().ToArray(), value.Resources, value.EffectShaders, page.Definition);
                    return new DrawingStageRun(pageInput, pageLogical, pageLogical.Length) { Parent = run, ShaderTarget = run.ShaderTarget, Pipelines = [run.Pipelines[index]] };
                }).ToArray();
            }

            return new(run);
        });
    });

    /// <summary>Gets a factory resolving only the exact fixed references declared by this drawing schema.</summary>
    public static GraphicsCpuStageFactory<GeometryDraw, ReferencedDraw> ResolveReferences { get; } = new(
        shape =>
        {
            if (!_geometrySchemas.TryGetValue(shape, out DrawingStageShape<GeometryDraw>? input))
            {
                throw new ArgumentException("Reference resolution requires geometry output.", nameof(shape));
            }

            DrawingProgramLayout program = input.Program;
            var output = new DrawingStageShape<ReferencedDraw>(program, value => value.Run);
            var accesses = new List<GraphicsResourceAccess>();
            var references = new List<GraphicsReferenceRequirement>();
            foreach (IDrawingStageStream stream in program.Streams)
            {
                accesses.Add(new(input.Fields[stream.Data], GraphicsAccessKind.Read, TextureState.Undefined, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead), GraphicsResourceRange.Whole));
                references.Add(stream.Reference<GeometryDraw>(input.Fields[stream.Data]));
            }

            for (int index = 0; index < program.Definition.Textures.Count; index++)
            {
                accesses.Add(new(input.Fields[index + 1], GraphicsAccessKind.Read, TextureState.Sampled, new(PipelineStage.FragmentShader, ResourceAccess.ShaderRead), new(program.Definition.Textures[index].View)));
                references.Add(GraphicsReferenceRequirement.Texture((GraphicsResourceField<GeometryDraw, IGraphicsTexture>)input.Fields[index + 1], program.Definition.Textures[index].View));
            }

            references.AddRange(program.Samplers.Select(GraphicsReferenceRequirement.Sampler));
            GraphicsResourceOrigin[] origins = output.Fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(input.Fields[index]))).ToArray();
            var contract = new GraphicsStageContract<GeometryDraw, ReferencedDraw>(shape, output.Shape, origins, accesses, GraphicsStageEffects.None, references: references);
            _referenceSchemas.Add(output.Shape, output);
            return new(contract, (context, value) =>
            {
                DrawingStageRun run = value.Run;
                foreach (IDrawingStageStream stream in program.Streams)
                {
                    stream.Resolve(context, run);
                }

                for (int index = 0; index < program.Definition.Textures.Count; index++)
                {
                    run.References[index + 1] = context.TextureReference(run.Value<GraphicsResourceValue<IGraphicsTexture>>(index + 1), program.Definition.Textures[index].View);
                }

                foreach (SamplerDesc sampler in program.Samplers)
                {
                    run.Samplers.Add(sampler, context.SamplerReference(sampler));
                }

                return new(run);
            });
        },
        ExpandReferences);

    /// <summary>Gets a factory packing and writing declared Upload storage after reference materialization.</summary>
    public static GraphicsAsyncCpuStageFactory<ReferencedDraw, PreparedDraw> PrepareUploadAsync { get; } = new(
        shape =>
        {
            if (!_referenceSchemas.TryGetValue(shape, out DrawingStageShape<ReferencedDraw>? input))
            {
                throw new ArgumentException("Packing requires fixed reference output.", nameof(shape));
            }

            DrawingProgramLayout program = input.Program;
            var output = new DrawingStageShape<PreparedDraw>(program, value => value.Run);
            GraphicsResourceOrigin[] origins = output.Fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(input.Fields[index]))).ToArray();
            GraphicsResourceAccess[] accesses = program.Streams.Select(stream => new GraphicsResourceAccess(input.Fields[stream.Upload], GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Host, ResourceAccess.HostWrite), GraphicsResourceRange.Whole, discard: true)).ToArray();
            var contract = new GraphicsStageContract<ReferencedDraw, PreparedDraw>(shape, output.Shape, origins, accesses, GraphicsStageEffects.None);
            _preparedSchemas.Add(output.Shape, output);
            return new(contract, async (context, value, token) =>
            {
                foreach (IDrawingStageStream stream in program.Streams)
                {
                    token.ThrowIfCancellationRequested();
                    await stream.PackAsync(context, value.Run, token).ConfigureAwait(false);
                }

                return new(value.Run);
            });
        },
        ExpandUpload);
}
