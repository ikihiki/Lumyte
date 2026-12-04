using System.Reflection;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.RenderGraph.Tests;

/// <summary>Guards the contract-only public pipeline surface independently of internal engine compatibility.</summary>
public sealed class GraphicsContractPublicSurfaceTests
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
        MethodInfo invoke = Assert.Single(typeof(GraphicsPipelineBuilder).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "Invoke");
        Assert.Equal(typeof(GraphicsPipelineTemplate<,>), invoke.GetParameters()[0].ParameterType.GetGenericTypeDefinition());
        Assert.DoesNotContain(typeof(GraphicsPipelineBuilder).Assembly.GetExportedTypes(), type => type.Name is "GraphicsTemplateArguments" or "GraphicsTemplatePass" or "GraphicsTemplateContext" or "GraphicsTemplatePreparationContext" or "GraphicsTemplateParameter" or "GraphicsPipelineTemplate");
    }

    /// <summary>The imperative facade returns only adapter-owned mutable passes and recording contexts.</summary>
    [Fact]
    public void RenderGraphDoesNotLeakLegacyTemplateAuthorTypes()
    {
        Type adapter = typeof(RenderGraph);
        MethodInfo pass = Assert.Single(adapter.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "AddPass");
        Assert.Equal(typeof(RenderGraphPass), pass.ReturnType);
        Assert.Equal(typeof(Action<RenderGraphRecordingContext>), pass.GetParameters()[1].ParameterType);
        MethodInfo compile = Assert.Single(adapter.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly), method => method.Name == "Compile");
        Assert.Equal(typeof(GraphicsInputStage<,>), compile.GetParameters()[0].ParameterType.GetGenericTypeDefinition());
    }
}
