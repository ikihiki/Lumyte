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
public sealed partial class DrawingPipelineCpuTests
{
    private static TextureDesc Target => new() { Width = 8, Height = 8, Format = TextureFormat.Rgba16Float, Usage = TextureUsage.RenderAttachment | TextureUsage.Sampled };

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
