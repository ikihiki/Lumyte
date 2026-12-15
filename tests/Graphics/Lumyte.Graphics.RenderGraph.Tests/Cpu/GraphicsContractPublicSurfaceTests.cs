using System.Reflection;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Guards the contract-only public pipeline surface independently of internal engine compatibility.</summary>
public sealed partial class GraphicsContractPublicSurfaceTests
{
    /// <summary>Pipeline authors cannot discover the old graph declaration or runtime binding-map methods.</summary>
    [Fact]
    public void PipelineBuildersExposeOnlyTypedAuthoringAndInvocation()
    {
        string[] forbidden = ["AddPass", "AddPassAsync", "CreateTexture", "InputTexture", "CreateBuffer", "InputBuffer", "ShaderDataBuffer", "ImportTexture", "ImportBuffer", "ImportShaderDataBuffer", "GetOrImportBuffer", "GetOrImportShaderDataBuffer", "CreateShaderDataBuffer", "CreateUploadShaderDataBuffer", "MarkOutput", "ExportTexture", "ExportBuffer", "ExportShaderDataBuffer", "Parameter", "ValidateInvocation"];
        foreach (Type type in new[] { typeof(GraphicsPipelineBuilder), typeof(GraphicsPipelineTemplateBuilder), typeof(GraphicsPipelinePass) })
        {
            MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly);
            Assert.DoesNotContain(methods, method => forbidden.Contains(method.Name, StringComparer.Ordinal));
            if (type == typeof(GraphicsPipelinePass))
            {
                Assert.DoesNotContain(methods, method => method.Name.StartsWith("Use", StringComparison.Ordinal) || method.Name is "DependsOn" or "KeepAlive");
            }
        }

        MethodInfo compile = Assert.Single(typeof(GraphicsPipelineTemplateBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "Compile");
        Assert.Single(compile.GetParameters());
        Assert.Equal(typeof(GraphicsValue<>), compile.GetParameters()[0].ParameterType.GetGenericTypeDefinition());
        MethodInfo invoke = Assert.Single(typeof(GraphicsPipelineBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "Invoke" && method.IsGenericMethod);
        Assert.Equal(typeof(GraphicsPipelineTemplate<,>), invoke.GetParameters()[0].ParameterType.GetGenericTypeDefinition());
        Assert.DoesNotContain(typeof(GraphicsPipelineBuilder).Assembly.GetExportedTypes(), type => type.Name is "GraphicsTemplateArguments" or "GraphicsTemplatePass" or "GraphicsTemplateContext" or "GraphicsTemplatePreparationContext" or "GraphicsTemplateParameter" or "GraphicsPipelineTemplate");
    }

    /// <summary>Standalone callers cannot reach pipeline author or runtime types through public signatures.</summary>
    [Fact]
    public void StandaloneSurfaceIsTransitivelyPipelineFree()
    {
        var pending = new Queue<Type>();
        var seen = new HashSet<Type>();
        pending.Enqueue(typeof(RenderGraph));
        while (pending.TryDequeue(out Type? type))
        {
            Assert.NotEqual("Lumyte.Graphics.Pipelines", type.Namespace);
            foreach (Type argument in type.GetGenericArguments())
            {
                pending.Enqueue(argument);
            }

            if (type.Namespace != "Lumyte.Graphics.RenderGraph" || !seen.Add(type))
            {
                continue;
            }

            foreach (MethodInfo method in type.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                if (type == typeof(RenderGraph) && method.Name is "CompileToTemplate" or "TextureField" or "BufferField" or "ShaderDataField")
                {
                    continue;
                }

                pending.Enqueue(method.ReturnType);
                foreach (ParameterInfo parameter in method.GetParameters())
                {
                    pending.Enqueue(parameter.ParameterType);
                }
            }
        }
    }

    /// <summary>The imperative facade returns only adapter-owned mutable passes and recording contexts.</summary>
    [Fact]
    public void RenderGraphDoesNotLeakLegacyTemplateAuthorTypes()
    {
        Type adapter = typeof(RenderGraph);
        MethodInfo pass = Assert.Single(adapter.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "AddPass");
        Assert.Equal(typeof(StandaloneRenderGraphPass), pass.ReturnType);
        Assert.Equal(typeof(Action<StandaloneRenderGraphContext>), pass.GetParameters()[1].ParameterType);
        MethodInfo compile = Assert.Single(adapter.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "CompileToTemplate");
        Assert.Empty(compile.GetParameters());
        Assert.Equal(typeof(GraphicsBoundPipelineTemplate), compile.ReturnType);
        Assert.DoesNotContain(adapter.GetMethods(BindingFlags.Public | BindingFlags.Instance), method => method.Name is "InputTexture" or "InputBuffer" or "InputShaderDataBuffer" or "TextureField" or "BufferField" or "ShaderDataField");
        Assert.DoesNotContain(adapter.Assembly.GetExportedTypes(), type => type.Name is "RenderGraphTemplateBuilder" or "RenderGraphPass" or "RenderGraphRecordingContext");
    }
}
