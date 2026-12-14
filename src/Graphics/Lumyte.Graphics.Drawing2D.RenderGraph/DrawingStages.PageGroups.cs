using System.Runtime.CompilerServices;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Pipelines;

namespace Lumyte.Graphics.Drawing2D.RenderGraph;

/// <summary>Expands multi-page components into independently bounded ordinary stage operations.</summary>
public static partial class DrawingStages
{
    private static GraphicsValue<ReferencedDraw>? ExpandReferences(GraphicsPipelineTemplateBuilder builder, string name, GraphicsValue<GeometryDraw> input)
        => _geometrySchemas.TryGetValue(input.Shape, out DrawingStageShape<GeometryDraw>? schema) && schema.Program.Group is not null
            ? ExpandPages(builder, name, input, schema, _geometrySchemas, _referenceSchemas, value => value.Run, run => new GeometryDraw(run), value => value.Run, run => new ReferencedDraw(run), (child, page) => child.Stage("references", page, ResolveReferences), false)
            : null;

    private static GraphicsValue<PreparedDraw>? ExpandUpload(GraphicsPipelineTemplateBuilder builder, string name, GraphicsValue<ReferencedDraw> input)
        => _referenceSchemas.TryGetValue(input.Shape, out DrawingStageShape<ReferencedDraw>? schema) && schema.Program.Group is not null
            ? ExpandPages(builder, name, input, schema, _referenceSchemas, _preparedSchemas, value => value.Run, run => new ReferencedDraw(run), value => value.Run, run => new PreparedDraw(run), (child, page) => child.StageAsync("pack", page, PrepareUploadAsync), false)
            : null;

    private static GraphicsValue<TransferredDraw>? ExpandTransfer(GraphicsPipelineTemplateBuilder builder, string name, GraphicsValue<PreparedDraw> input)
        => _preparedSchemas.TryGetValue(input.Shape, out DrawingStageShape<PreparedDraw>? schema) && schema.Program.Group is not null
            ? ExpandPages(builder, name, input, schema, _preparedSchemas, _transferredSchemas, value => value.Run, run => new PreparedDraw(run), value => value.Run, run => new TransferredDraw(run), (child, page) => child.Stage("transfer", page, Transfer), true)
            : null;

    private static GraphicsValue<DrawOutput>? ExpandDraw(GraphicsPipelineTemplateBuilder builder, string name, GraphicsValue<TransferredDraw> input, GraphicsResourceValue<IGraphicsTexture> target)
    {
        if (!_transferredSchemas.TryGetValue(input.Shape, out DrawingStageShape<TransferredDraw>? schema) || schema.Program.Group is not { } group)
        {
            return null;
        }

        return builder.SubPipeline(name, input, child =>
        {
            GraphicsValue<DrawOutput> last = default;
            for (int page = 0; page < group.Programs.Length; page++)
            {
                GraphicsValue<TransferredDraw> selected = ProjectPage(child, schema, _transferredSchemas, value => value.Run, run => new TransferredDraw(run), page, true);
                last = child.Stage($"draw-page-{page}", selected, Draw2D(target));
            }

            return last;
        });
    }

    private static GraphicsValue<TResult> ExpandPages<T, TResult>(GraphicsPipelineTemplateBuilder builder, string name, GraphicsValue<T> input, DrawingStageShape<T> schema, ConditionalWeakTable<GraphicsShape<T>, DrawingStageShape<T>> inputs, ConditionalWeakTable<GraphicsShape<TResult>, DrawingStageShape<TResult>> outputs, Func<T, DrawingStageRun> read, Func<DrawingStageRun, T> wrap, Func<TResult, DrawingStageRun> readResult, Func<DrawingStageRun, TResult> wrapResult, Func<GraphicsSubPipeline<T>, GraphicsValue<T>, GraphicsValue<TResult>> connect, bool recording)
    {
        DrawingProgramGroup group = schema.Program.Group!;
        var output = new DrawingStageShape<TResult>(schema.Program, readResult);
        outputs.Add(output.Shape, output);
        return builder.SubPipeline(name, input, child =>
        {
            GraphicsValue<TResult> last = default;
            for (int page = 0; page < group.Programs.Length; page++)
            {
                GraphicsValue<T> selected = ProjectPage(child, schema, inputs, read, wrap, page, recording);
                last = connect(child, selected);
            }

            GraphicsResourceOrigin[] origins = output.Fields.Select((field, index) => new GraphicsResourceOrigin(field, schema.Program.Resources[index].Source(child.Input, schema.Fields[index]))).ToArray();
            var contract = new GraphicsStageContract<TResult, TResult>(last.Shape, output.Shape, origins, [], GraphicsStageEffects.None);
            return recording
                ? child.Stage("page-group-result", last, new GraphicsRecordingStage<TResult, TResult>(contract, (_, value) => wrapResult(readResult(value).Parent!)))
                : child.Stage("page-group-result", last, new GraphicsCpuStage<TResult, TResult>(contract, (_, value) => wrapResult(readResult(value).Parent!)));
        });
    }

    private static GraphicsValue<T> ProjectPage<T>(GraphicsSubPipeline<T> child, DrawingStageShape<T> source, ConditionalWeakTable<GraphicsShape<T>, DrawingStageShape<T>> schemas, Func<T, DrawingStageRun> read, Func<DrawingStageRun, T> wrap, int page, bool recording)
    {
        DrawingProgramGroup group = source.Program.Group!;
        var output = new DrawingStageShape<T>(group.Programs[page], read);
        schemas.Add(output.Shape, output);
        GraphicsResourceOrigin[] origins = output.Fields.Select((field, index) => new GraphicsResourceOrigin(field, GraphicsResourceSource.Field(source.Fields[group.Mappings[page][index]]))).ToArray();
        var contract = new GraphicsStageContract<T, T>(source.Shape, output.Shape, origins, [], GraphicsStageEffects.None);
        GraphicsValue<T> projected = recording
            ? child.Stage($"page-{page}-input", child.Input, new GraphicsRecordingStage<T, T>(contract, (_, value) => wrap(read(value).Pages[page])))
            : child.Stage($"page-{page}-input", child.Input, new GraphicsCpuStage<T, T>(contract, (_, value) => wrap(read(value).Pages[page])));

        // This is a page projection, not consumption of the aggregate's last opaque reference payload.
        // Execution/culling edges stay intact; declared shader-data allocations retain table identity.
        projected.Producer!.DataDependency = null;
        return projected;
    }
}
