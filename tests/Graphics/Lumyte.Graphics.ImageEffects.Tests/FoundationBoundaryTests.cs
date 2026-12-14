using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.ImageEffects.Tests;

/// <summary>Guards the independently consumable graphics foundation boundary.</summary>
public sealed class FoundationBoundaryTests
{
    /// <summary>Neither effects nor their common recording owner can load the upper render graph.</summary>
    [Fact]
    public void EffectsAndFoundationHaveNoRenderGraphAssemblyReference()
    {
        foreach (System.Reflection.Assembly assembly in new[] { typeof(EffectImage).Assembly, typeof(GraphicsPipelineBuilder).Assembly })
        {
            Assert.DoesNotContain(assembly.GetReferencedAssemblies(), name => name.Name == "Lumyte.Graphics.RenderGraph");
            foreach (Type type in assembly.GetExportedTypes())
            {
                Assert.DoesNotContain("RenderGraph", type.FullName ?? string.Empty);
                foreach (System.Reflection.MethodInfo method in type.GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.DeclaredOnly))
                {
                    Assert.NotEqual("Lumyte.Graphics.RenderGraph", method.ReturnType.Assembly.GetName().Name);
                    Assert.DoesNotContain(method.GetParameters(), parameter => parameter.ParameterType.Assembly.GetName().Name == "Lumyte.Graphics.RenderGraph");
                }
            }
        }
    }
}
