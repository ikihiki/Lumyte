using System.Reflection;
using Lumyte.Graphics.Abstractions;
using Lumyte.Graphics.Benchmarks.Testing;
using Lumyte.Graphics.Drawing2D;
using Lumyte.Graphics.Drawing2D.RenderGraph;
using Lumyte.Graphics.Pipelines;
using Lumyte.Mathematics.Colors;
using Xunit;

namespace Lumyte.Graphics.Tests;

/// <summary>Exercises actual builtin template lowering on the managed recording backend, without claiming pixel execution.</summary>
public sealed class DrawingPipelineCpuTests
{
    private static TextureDesc Target => new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

    /// <summary>Checks native resources and execution owners are fresh for two uses of one immutable definition.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task TwoFramesHaveFreshOwnersAndNoSubmissionAsync()
    {
        using var device = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        AssertDetached(template, new HashSet<object>(ReferenceEqualityComparer.Instance));
        long previousShaders = 0;
        for (int frame = 0; frame < 2; frame++)
        {
            using (var resources = new DrawingPipelineResources2D(device))
            using (var graph = new GraphicsPipelineBuilder(device))
            {
                GraphicsPipelineTexture target = graph.CreateTexture(Target);
                graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
                graph.MarkOutput(target);
                using CompiledGraphicsPipeline plan = graph.Compile();
                using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
                await plan.RecordAsync(commands);
                Assert.True(device.Counters.ShaderCreates > previousShaders);
                previousShaders = device.Counters.ShaderCreates;
                Assert.Equal(0, device.Counters.Submissions);
                commands.Dispose();
                plan.Dispose();
            }

            Assert.Equal(0, device.Counters.LiveResources);
        }
    }

    /// <summary>Checks final culling suppresses every builtin mapping, native shader preparation and temporary allocation.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task DeadDrawingDoesNotPrepareOrAllocateAsync()
    {
        using var device = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        using var resources = new DrawingPipelineResources2D(device);
        using var graph = new GraphicsPipelineBuilder(device);
        graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = graph.CreateTexture(Target) }, new GraphicsTemplateArguments().Set(template.Resources, resources));
        using CompiledGraphicsPipeline plan = graph.Compile();
        using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
        await plan.RecordAsync(commands);
        Assert.Equal(0, plan.Statistics.LivePasses);
        Assert.Equal(0, device.Counters.ShaderCreates);
        Assert.Equal(0, device.Counters.BufferCreates);
        Assert.Equal(0, device.Counters.TextureCreates);
        commands.Dispose();
    }

    /// <summary>Checks partial native preparation failure retires all allocations and a fresh invocation can reuse the same definition.</summary>
    /// <returns>The recording-only CPU regression.</returns>
    [Fact]
    public async Task WrongDeviceFailureCleansUpAndFreshInvocationSucceedsAsync()
    {
        using var device = new CpuGraphicsDevice();
        using var foreign = new CpuGraphicsDevice();
        using DrawingPipelineTemplate2D template = CreateTemplate(device);
        using (var resources = new DrawingPipelineResources2D(foreign))
        using (var graph = new GraphicsPipelineBuilder(device))
        {
            GraphicsPipelineTexture target = graph.CreateTexture(Target);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
            graph.MarkOutput(target);
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await Assert.ThrowsAsync<ArgumentException>(async () => await plan.RecordAsync(commands));
            Assert.Equal(0, device.Counters.Draws);
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal(0, device.Counters.LiveResources);
        using (var resources = new DrawingPipelineResources2D(device))
        using (var graph = new GraphicsPipelineBuilder(device))
        {
            GraphicsPipelineTexture target = graph.CreateTexture(Target);
            graph.Invoke(template.Template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [template.Target] = target }, new GraphicsTemplateArguments().Set(template.Resources, resources));
            graph.MarkOutput(target);
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            Assert.True(device.Counters.Draws > 0);
            commands.Dispose();
            plan.Dispose();
        }

        Assert.Equal(0, device.Counters.LiveResources);
        Assert.Equal(0, foreign.Counters.LiveResources);
    }

    /// <summary>Checks callback effects are rejected rather than captured or replayed by template mode.</summary>
    [Fact]
    public void ArbitraryCallbacksRemainExplicitLegacyOnly()
    {
        using var device = new CpuGraphicsDevice();
        var canvas = new RenderGraphCanvas2D();
        canvas.Begin();
        canvas.BeginLayer(new() { ContentBounds = new(0, 0, 8, 8), Effects = _ => throw new InvalidOperationException("must not run") });
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
        canvas.EndLayer();
        Assert.Throws<NotSupportedException>(() => DrawingPipelineTemplate2D.Compile(canvas.End(), new() { Description = Target, LoadOp = AttachmentLoadOp.Clear }, device.Caps));
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Checks external authors can declare a drawing list directly in a shared template and reuse it.</summary>
    /// <returns>The direct declaration regression.</returns>
    [Fact]
    public async Task DirectListDeclarationComposesAndReusesAsync()
    {
        using var device = new CpuGraphicsDevice();
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
        DrawList2D list = canvas.End();
        var author = new GraphicsPipelineTemplateBuilder();
        GraphicsTemplateTexture output = author.InputTexture(Target);
        GraphicsTemplateParameter<DrawingPipelineResources2D> native = author.Parameter<DrawingPipelineResources2D>();
        DrawingPipelineTemplate2D.Declare(author, list, new() { Description = Target, LoadOp = AttachmentLoadOp.Clear }, output, [], native, device.Caps);
        using GraphicsPipelineTemplate template = author.Compile();
        AssertDetached(template, new HashSet<object>(ReferenceEqualityComparer.Instance));
        for (int frame = 0; frame < 2; frame++)
        {
            using var resources = new DrawingPipelineResources2D(device);
            using var graph = new GraphicsPipelineBuilder(device);
            GraphicsPipelineTexture target = graph.CreateTexture(Target);
            graph.Invoke(template, new Dictionary<GraphicsTemplateTexture, GraphicsPipelineTexture> { [output] = target }, new GraphicsTemplateArguments().Set(native, resources));
            graph.MarkOutput(target);
            using CompiledGraphicsPipeline plan = graph.Compile();
            using IGraphicsCommandBuffer commands = device.CreateCommandBuffer(new());
            await plan.RecordAsync(commands);
            commands.Dispose();
        }

        Assert.Equal(2, device.Counters.Draws);
        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Checks direct compilation copies geometry values without retaining a graph-local target subtype.</summary>
    /// <param name="layered">Whether the source uses the layered direct-list entry point.</param>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DirectCompilationDoesNotRetainGraphBoundGeometry(bool layered)
    {
        using var device = new CpuGraphicsDevice();
        using var graph = new GraphicsPipelineBuilder(device);
        var geometry = new RenderTargetBinding2D { Texture = graph.CreateTexture(Target), Description = Target, LoadOp = AttachmentLoadOp.Clear };
        DrawingPipelineTemplate2D template;
        if (layered)
        {
            var canvas = new RenderGraphCanvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
            template = DrawingPipelineTemplate2D.Compile(canvas.End(), geometry, device.Caps);
        }
        else
        {
            var canvas = new Canvas2D();
            canvas.Begin();
            canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 1));
            template = DrawingPipelineTemplate2D.Compile(canvas.End(), geometry, device.Caps);
        }

        using (template)
        {
            graph.Dispose();
            AssertDetached(template, new HashSet<object>(ReferenceEqualityComparer.Instance));
        }

        Assert.Equal(0, device.Counters.LiveResources);
    }

    /// <summary>Checks no intermediate compilation lifecycle leaks through exported types or recursively nested public signatures.</summary>
    [Fact]
    public void PublicDrawingSurfaceHasNoDetachedAnalysisHandle()
    {
        Assembly[] assemblies = [typeof(Canvas2D).Assembly, typeof(DrawingPipelineTemplate2D).Assembly];
        Assert.Null(assemblies[0].GetType("Lumyte.Graphics.Drawing2D.DrawingPipelineAnalysis2D"));
        var visited = new HashSet<Type>();
        foreach (Type type in assemblies.SelectMany(assembly => assembly.GetExportedTypes()))
        {
            Assert.DoesNotContain("Analysis", type.Name, StringComparison.Ordinal);
            Assert.False(type.GetProperty("Pages") is not null && type.GetProperty("Target") is not null && type.GetProperty("Textures") is not null && type.GetProperty("Samplers") is not null);
            CheckSignatureType(type, visited);
            if (type.BaseType is { } parent)
            {
                CheckSignatureType(parent, visited);
            }

            foreach (Type contract in type.GetInterfaces().Where(contract => contract.IsVisible))
            {
                CheckSignatureType(contract, visited);
            }

            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (member is MethodBase method)
                {
                    foreach (ParameterInfo parameter in method.GetParameters())
                    {
                        CheckSignatureType(parameter.ParameterType, visited);
                    }

                    if (method.IsGenericMethod)
                    {
                        foreach (Type argument in method.GetGenericArguments())
                        {
                            CheckSignatureType(argument, visited);
                        }
                    }
                }

                if (member is MethodInfo operation)
                {
                    CheckSignatureType(operation.ReturnType, visited);
                }

                if (member is PropertyInfo property)
                {
                    CheckSignatureType(property.PropertyType, visited);
                }

                if (member is FieldInfo field)
                {
                    CheckSignatureType(field.FieldType, visited);
                }

                if (member is EventInfo signal && signal.EventHandlerType is { } handler)
                {
                    CheckSignatureType(handler, visited);
                }
            }
        }
    }

    private static void CheckSignatureType(Type type, HashSet<Type> visited)
    {
        if (!visited.Add(type))
        {
            return;
        }

        Assert.DoesNotContain("DrawingPipelineAnalysis2D", type.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("DrawingRecordCompilation2D", type.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("DrawingRecordCompiler2D", type.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("DrawingPageAnalysis2D", type.Name, StringComparison.Ordinal);
        Assert.DoesNotContain("DrawingTextureSchema2D", type.Name, StringComparison.Ordinal);
        if (type.HasElementType)
        {
            CheckSignatureType(type.GetElementType()!, visited);
            return;
        }

        if (type.IsGenericParameter)
        {
            foreach (Type constraint in type.GetGenericParameterConstraints())
            {
                CheckSignatureType(constraint, visited);
            }

            return;
        }

        Assert.True(type.IsVisible, type.FullName);
        if (type.IsGenericType)
        {
            CheckSignatureType(type.GetGenericTypeDefinition(), visited);
            foreach (Type argument in type.GetGenericArguments())
            {
                CheckSignatureType(argument, visited);
            }
        }
    }

    private static DrawingPipelineTemplate2D CreateTemplate(CpuGraphicsDevice device)
    {
        var canvas = new Canvas2D();
        canvas.Begin();
        canvas.FillRect(new(0, 0, 8, 8), new SRgba<float>(1, 0, 0, 0.5f));
        canvas.Save();
        canvas.ClipRect(new(1.5f, 0, 4, 8));
        canvas.FillCircle(new(4, 4), 20, PaintGraph2D.LinearGradient(new(0, 0), new(8, 0), [new(0, new(1, 0, 0, 1)), new(1, new(0, 0, 1, 1))]));
        canvas.Restore();
        return DrawingPipelineTemplate2D.Compile(canvas.End(), new() { Description = Target, LoadOp = AttachmentLoadOp.Clear }, device.Caps);
    }

    private static void AssertDetached(object? value, HashSet<object> seen)
    {
        if (value is null || value.GetType().IsPrimitive || value.GetType().IsEnum || value is string || !seen.Add(value))
        {
            return;
        }

        Assert.False(value is IGraphicDevice or IGraphicsTexture or IGraphicsTextureView or IGraphicsSampler or IGraphicsPipeline or GraphicsPipelineResource or DrawList2D or RenderGraphDrawList2D or GraphicsTemplatePreparationContext);
        if (value is Array array)
        {
            foreach (object? element in array)
            {
                AssertDetached(element, seen);
            }

            return;
        }

        for (Type? type = value.GetType(); type is not null; type = type.BaseType)
        {
            foreach (FieldInfo field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                AssertDetached(field.GetValue(value), seen);
            }
        }
    }
}
