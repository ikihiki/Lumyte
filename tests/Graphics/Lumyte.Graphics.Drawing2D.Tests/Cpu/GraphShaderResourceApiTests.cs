using System.Reflection;
using Lumyte.Graphics.Pipelines;
using Xunit;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Guards the logical graph API against exposing backend table management.</summary>
public sealed partial class GraphShaderResourceApiTests
{
    /// <summary>Graph exports must not require plans, reservations, partitions, slots, or table capacities.</summary>
    [Fact]
    public void ExportedGraphContractsHideTableManagement()
    {
        Type[] exports = typeof(GraphicsPipelineContext).Assembly.GetExportedTypes();
        Assert.DoesNotContain(exports, type => type.Name is "RenderGraphArguments" or "RenderGraphArgumentExtensions");
        var visited = new HashSet<Type>();
        foreach (Type type in exports)
        {
            Check(type);
        }

        void Check(Type type)
        {
            if (type.IsByRef || type.IsArray || type.IsPointer)
            {
                Check(type.GetElementType()!);
                return;
            }

            Assert.False(type.Name.Contains("ArgumentTable", StringComparison.Ordinal), type.FullName);
            Assert.DoesNotContain(type.Name, new[] { "ArgumentPartition", "RenderGraphArguments", "RenderGraphArgumentExtensions" });
            foreach (Type argument in type.IsGenericType ? type.GetGenericArguments() : [])
            {
                Check(argument);
            }

            if (!visited.Add(type) || (type.Namespace != typeof(GraphicsPipelineContext).Namespace && type.Name != "ShaderResources"))
            {
                return;
            }

            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotContain(member.Name, new[] { "GetArguments", "SetArgumentTable", "Materialize", "Seal", "Registrations", "Reserve", "Attach", "Table", "TextureCapacity", "SamplerCapacity", "BufferCapacity" });
                if (member is ConstructorInfo constructor)
                {
                    foreach (ParameterInfo parameter in constructor.GetParameters())
                    {
                        Check(parameter.ParameterType);
                    }
                }
                else if (member is MethodInfo method)
                {
                    Check(method.ReturnType);
                    foreach (ParameterInfo parameter in method.GetParameters())
                    {
                        Check(parameter.ParameterType);
                        Assert.NotEqual("privateBuffers", parameter.Name);
                    }
                }
                else if (member is PropertyInfo property)
                {
                    Check(property.PropertyType);
                }
                else if (member is FieldInfo field)
                {
                    Check(field.FieldType);
                }
            }

            if (type.BaseType is Type parent)
            {
                Check(parent);
            }

            foreach (Type contract in type.GetInterfaces())
            {
                Check(contract);
            }
        }
    }

    /// <summary>Graph callers do not construct root shims or extract pending registration references.</summary>
    [Fact]
    public void PublicRegistrationWrappersAreAbsent()
    {
        Type[] types = typeof(Lumyte.Graphics.Abstractions.ShaderResources).Assembly.GetExportedTypes()
            .Concat(typeof(DrawingArgumentPlan2D).Assembly.GetExportedTypes()).ToArray();
        Assert.DoesNotContain(types, type => type.IsGenericTypeDefinition && (type.Name == "ArgumentRegistration`1" || type.Name == "DrawingArgumentRegistration2D`1"));
        Type[] graphTypes = typeof(GraphicsPipelineContext).Assembly.GetExportedTypes();
        Assert.Contains(graphTypes, type => type.Name == "GraphicsPipelineRenderEncoder");
        Assert.Contains(graphTypes, type => type.Name == "GraphicsPipelineComputeEncoder");
    }

    /// <summary>Logical graph inputs and encoders never expose native registration or root-argument shims.</summary>
    [Fact]
    public void LogicalGraphInputsAndEncodersHaveNoNativeEscape()
    {
        Type[] exports = typeof(GraphicsPipelineContext).Assembly.GetExportedTypes();
        Assert.DoesNotContain(exports, type => type.Name is "RenderGraphShaderResources" or "PassResources" or "PassShaderResources");
        foreach (Type type in exports)
        {
            Assert.DoesNotContain(type.GetMethods(), method => method.Name is "CreateShaderResources" or "UseShaderResources" or "CreateModuleShaderResources" or "DescribeModuleShaderResources" or "RegisterModuleTexture" or "RegisterModuleBuffer");
        }

        Assert.All(typeof(DrawingArgumentPlan2D).GetConstructors(), constructor =>
            Assert.DoesNotContain(constructor.GetParameters(), parameter => parameter.Name is "resourceFactory" or "graphFallback" or "samplerFactory"));

        foreach (Type encoder in typeof(GraphicsPipelineContext).Assembly.GetExportedTypes().Where(type => type.Name is "GraphicsPipelineRenderEncoder" or "GraphicsPipelineComputeEncoder"))
        {
            Assert.DoesNotContain(encoder.GetInterfaces(), type => type == typeof(Lumyte.Graphics.Abstractions.IRenderEncoder) || type == typeof(Lumyte.Graphics.Abstractions.IComputeEncoder));
            foreach (MemberInfo member in encoder.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
            {
                Assert.DoesNotContain(member.Name, new[] { "SetArgumentTable", "Underlying", "Native", "Commands", "Reference", "Table" });
                if (member is MethodInfo method)
                {
                    Assert.DoesNotContain(method.GetParameters(), parameter => parameter.ParameterType.Name.Contains("ShaderValueSnapshot", StringComparison.Ordinal) || parameter.ParameterType.Name.Contains("IShaderArguments", StringComparison.Ordinal));
                }
            }
        }
    }
}
