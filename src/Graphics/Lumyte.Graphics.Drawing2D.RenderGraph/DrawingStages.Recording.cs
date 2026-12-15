using System.Numerics;
using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Provides distinct synchronous transfer and ordered drawing components.</summary>
public static partial class DrawingStages
{
    private static readonly ConditionalWeakTable<GraphicsShape<TransferredDraw>, DrawingStageShape<TransferredDraw>> _transferredSchemas = new();

    /// <summary>Gets the explicit transfer component initializing device-local draw buffers.</summary>
    public static GraphicsRecordingStageFactory<PreparedDraw, TransferredDraw> Transfer { get; } = new(
        shape =>
        {
            if (!_preparedSchemas.TryGetValue(shape, out DrawingStageShape<PreparedDraw>? input))
            {
                throw new ArgumentException("Transfer requires completed upload packing.", nameof(shape));
            }

            DrawingProgramLayout program = input.Program;
            var output = new DrawingStageShape<TransferredDraw>(program, value => value.Run);
            GraphicsResourceOrigin[] origins = output.Fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(input.Fields[index]))).ToArray();
            GraphicsResourceAccess[] accesses = program.PreserveContent ? [] : program.Streams.SelectMany(stream => new GraphicsResourceAccess[]
            {
                new(input.Fields[stream.Upload], GraphicsAccessKind.Read, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyRead), GraphicsResourceRange.Whole),
                new(input.Fields[stream.Data], GraphicsAccessKind.Write, TextureState.Undefined, new(PipelineStage.Copy, ResourceAccess.CopyWrite), GraphicsResourceRange.Whole, discard: true),
            }).ToArray();
            var contract = new GraphicsStageContract<PreparedDraw, TransferredDraw>(shape, output.Shape, origins, accesses, GraphicsStageEffects.None);
            _transferredSchemas.Add(output.Shape, output);
            return new(contract, (context, value) =>
            {
                foreach (IDrawingStageStream stream in program.PreserveContent ? [] : program.Streams)
                {
                    stream.Copy(context, value.Run);
                }

                return new(value.Run);
            });
        },
        ExpandTransfer);

    /// <summary>Creates a draw component consuming only buffers initialized by the transfer component.</summary>
    /// <param name="target">The exact logical destination visible to the component.</param>
    /// <returns>A factory with fixed attachment, sampled-image and shader-data accesses.</returns>
    public static GraphicsRecordingStageFactory<TransferredDraw, DrawOutput> Draw2D(GraphicsResourceValue<IGraphicsTexture> target) => new(
        shape =>
        {
            if (!_transferredSchemas.TryGetValue(shape, out DrawingStageShape<TransferredDraw>? input))
            {
                throw new ArgumentException("Draw requires initialized transfer output.", nameof(shape));
            }

            DrawingProgramLayout program = input.Program;
            DrawingTargetInfo2D geometry = program.Definition.Target;
            var descriptor = GraphicsResourceDescriptor.Texture(geometry.Description);
            var targetField = new GraphicsResourceField<DrawOutput, IGraphicsTexture>("drawing2d.output", descriptor, value => value.Target);
            var output = new GraphicsShape<DrawOutput>([targetField]);
            var accesses = new List<GraphicsResourceAccess>();
            var references = new List<GraphicsReferenceRequirement>();
            foreach (IDrawingStageStream stream in program.Streams)
            {
                accesses.Add(new(input.Fields[stream.Data], GraphicsAccessKind.Read, TextureState.Undefined, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead), GraphicsResourceRange.Whole));
                references.Add(stream.Reference<TransferredDraw>(input.Fields[stream.Data]));
            }

            for (int index = 0; index < program.Definition.Textures.Count; index++)
            {
                TextureViewDesc view = program.Definition.Textures[index].View;
                accesses.Add(new(input.Fields[index + 1], GraphicsAccessKind.Read, TextureState.Sampled, new(PipelineStage.VertexShader | PipelineStage.FragmentShader, ResourceAccess.ShaderRead), new(view)));
                references.Add(GraphicsReferenceRequirement.Texture((GraphicsResourceField<TransferredDraw, IGraphicsTexture>)input.Fields[index + 1], view));
            }

            references.AddRange(program.Samplers.Select(GraphicsReferenceRequirement.Sampler));
            var attachmentView = new TextureViewDesc { MipLevelCount = 1, ArrayLayerCount = 1 };
            bool load = geometry.LoadOp == AttachmentLoadOp.Load;
            accesses.Add(new(targetField, load ? GraphicsAccessKind.ReadWrite : GraphicsAccessKind.Write, TextureState.ColorAttachment, new(PipelineStage.ColorOutput, load ? ResourceAccess.ColorRead | ResourceAccess.ColorWrite : ResourceAccess.ColorWrite), new(attachmentView), discard: !load));
            var contract = new GraphicsStageContract<TransferredDraw, DrawOutput>(shape, output, [new(targetField, GraphicsResourceSource.Logical(target))], accesses, GraphicsStageEffects.None, references: references);
            return new(contract, (context, value) =>
            {
                DrawingStageRun run = value.Run;
                GraphicsResourceValue<IGraphicsTexture> destination = context.Output(targetField);
                LRgba<double> clear = geometry.ClearColor.ToLinear<double>().PremultiplyLinear<double>();
                using GraphicsPipelineRenderEncoder encoder = context.BeginRenderPass(new()
                {
                    ColorAttachments = [new() { Texture = destination, ViewDesc = attachmentView, LoadOp = geometry.LoadOp, StoreOp = AttachmentStoreOp.Store, ClearValue = new(clear.R, clear.G, clear.B, clear.A) }],
                });
                encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new() { BlendEnable = true, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }] });
                encoder.SetViewport(new(0, 0, geometry.Description.Width, geometry.Description.Height, 0, 1));
                encoder.SetScissor(program.PlacementScissor ?? new(0, 0, geometry.Description.Width, geometry.Description.Height));
                encoder.SetBlendConstant(default);
                encoder.SetStencilReference(0);
                for (int index = 0; index < program.Pages.Length; index++)
                {
                    DrawingStagePage page = program.Pages[index];
                    encoder.SetPipeline(run.Pipelines[index]);
                    IGpuRef<DrawRecord2D> records = run.Reference<DrawRecord2D>(page.Records);
                    Vector2 size = new(geometry.Description.Width, geometry.Description.Height);
                    if (page.Mode == 4)
                    {
                        var arguments = new SimpleDrawRangeArguments2D(records, run.Reference<Vector4>(page.Numeric), 0, page.Count, size, geometry.PixelOrigin, 0, 0);
                        if (program.Placement is { } placement)
                        {
                            arguments = arguments with { PlacementLinear = placement.Linear, PlacementOffset = placement.Offset, ViewportLinear = placement.ViewportLinear, ViewportBounds = placement.ViewportBounds, Reserved1 = 2 };
                        }

                        DrawSimple(encoder, arguments, page.Count, run.Caps);
                    }
                    else if (page.Mode is 0 or 8 or 9 or 12 or 13)
                    {
                        Draw(encoder, new DrawRangeArguments2D<DrawBasicMetadata2D>(records, run.Reference<DrawBasicMetadata2D>(page.Metadata), 0, page.Count, size, geometry.PixelOrigin, 0, 0), page.Count, run.Caps, program.Placement);
                    }
                    else if (page.Mode == 1)
                    {
                        Draw(encoder, new DrawRangeArguments2D<DrawMaskMetadata2D>(records, run.Reference<DrawMaskMetadata2D>(page.Metadata), 0, page.Count, size, geometry.PixelOrigin, 0, 0), page.Count, run.Caps, program.Placement);
                    }
                    else if (page.Mode is 2 or 6 or 7 or 10 or 15 or 16)
                    {
                        Draw(encoder, new DrawRangeArguments2D<DrawImageMetadata2D>(records, run.Reference<DrawImageMetadata2D>(page.Metadata), 0, page.Count, size, geometry.PixelOrigin, 0, 0), page.Count, run.Caps, program.Placement);
                    }
                    else
                    {
                        Draw(encoder, new DrawRangeArguments2D<DrawPageMetadata2D>(records, run.Reference<DrawPageMetadata2D>(page.Metadata), 0, page.Count, size, geometry.PixelOrigin, 0, 0), page.Count, run.Caps, program.Placement);
                    }
                }

                if (program.Composite is { Scissor.Width: > 0, Scissor.Height: > 0 } composite)
                {
                    encoder.SetPipeline(run.Pipelines[0]);
                    encoder.SetRenderState(new() { Rasterization = new() { Cull = CullMode.None }, ColorTargets = [new() { BlendEnable = !composite.Replace && !composite.HasOriginal, Color = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha }, Alpha = new() { Source = BlendFactor.One, Destination = BlendFactor.OneMinusSourceAlpha } }] });
                    encoder.SetScissor(composite.Scissor);
                    var arguments = new DrawingArguments(run.Reference<DrawingInstruction>(program.CompositeInstructions), run.Reference<Vector4>(program.CompositeNumeric), (uint)composite.Instructions.Length, composite.ClipRoot, composite.BlendMode is { } blend ? 3u + (uint)blend : composite.HasOriginal ? 2u : 1u, 1, new(composite.SourceBounds.X, composite.SourceBounds.Y, composite.SourceBounds.Width, composite.SourceBounds.Height), composite.HasOriginal ? new(composite.OriginalBounds.X, composite.OriginalBounds.Y, composite.OriginalBounds.Width, composite.OriginalBounds.Height) : default, new(geometry.PixelOrigin, 0, 0), run.Reference<IGraphicsTextureView>(1), run.Reference<IGraphicsTextureView>(2), run.Samplers[DrawingProgramLayout.Nearest]);
                    encoder.SetArguments(in arguments);
                    encoder.Draw(3);
                }

                encoder.End();
                return new(destination);
            });
        },
        (builder, name, input) => ExpandDraw(builder, name, input, target));

    private static void Draw<T>(GraphicsPipelineRenderEncoder encoder, DrawRangeArguments2D<T> arguments, uint count, DeviceCaps caps, DrawingPlacement2D? placement = null)
        where T : struct, IShaderArguments
    {
        if (placement is { } move)
        {
            arguments = arguments with { PlacementLinear = move.Linear, PlacementOffset = move.Offset, ViewportLinear = move.ViewportLinear, ViewportBounds = move.ViewportBounds, Reserved1 = 2 };
        }

        if (DrawRecordResources2D.CanInstance<T>(caps))
        {
            encoder.SetArguments(in arguments);
            encoder.Draw(6, count);
            return;
        }

        for (uint index = 0; index < count; index++)
        {
            DrawRangeArguments2D<T> selected = arguments with { FirstRecord = index, RecordCount = 1 };
            encoder.SetArguments(in selected);
            encoder.Draw(6);
        }
    }

    private static void DrawSimple(GraphicsPipelineRenderEncoder encoder, SimpleDrawRangeArguments2D arguments, uint count, DeviceCaps caps)
    {
        if (caps.SupportsOrderedInstanceBlending)
        {
            encoder.SetArguments(in arguments);
            encoder.Draw(6, count);
            return;
        }

        for (uint index = 0; index < count; index++)
        {
            SimpleDrawRangeArguments2D selected = arguments with { FirstRecord = index, RecordCount = 1 };
            encoder.SetArguments(in selected);
            encoder.Draw(6);
        }
    }
}
