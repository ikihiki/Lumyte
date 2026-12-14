using System.Reflection;
using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks named color-space ownership in the compiled public dependency graph.</summary>
public sealed partial class SpacePublicApiTests
{
    private static readonly HashSet<string> _forbiddenNames = ["Rgba`1", "Rgb`1", "Gray`1", "GrayAlpha`1", "Bgr`1", "Bgra`1", "Argb`1", "Abgr`1", "Hsla`1", "Hsva`1", "Srgb8", "Rgb565", "Rgba4444", "Rgba5551", "Rgba1010102", "Bgra1010102", "Color2D", "SrgbGray`1", "LinearGray`1", "SrgbGrayAlpha`1", "LinearGrayAlpha`1", "SrgbRgb`1", "LinearRgb`1", "SrgbRgba`1", "LinearRgba`1", "SrgbBgr`1", "LinearBgr`1", "SrgbBgra`1", "LinearBgra`1", "SrgbArgb`1", "LinearArgb`1", "SrgbAbgr`1", "LinearAbgr`1", "SrgbHsla`1", "SrgbHsva`1", "SrgbRgba8"];

    private static void ValidateExtensionMetadata(Type type)
    {
        if (type.Namespace != "Lumyte.Mathematics.Colors" || !type.Name.StartsWith('<'))
        {
            return;
        }

        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        bool Attribute(MemberInfo member, string name) => member.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices." + name);
        bool Name(string value, string prefix) => value.StartsWith(prefix, StringComparison.Ordinal) && value.Length == prefix.Length + 32 && value[prefix.Length..].All(char.IsAsciiHexDigitUpper);
        Assert.True(type.IsNestedPublic && type.IsSealed && type.IsSpecialName && !type.IsGenericType, type.FullName);
        Type group = Name(type.Name, "<G>$") ? type : type.DeclaringType!;
        Assert.True(Name(group.Name, "<G>$"));
        Assert.True(Attribute(group, "ExtensionAttribute"));
        Type container = group.DeclaringType!;
        Assert.True(container.IsPublic && container.IsAbstract && container.IsSealed && !container.IsGenericType);
        Assert.True(Attribute(container, "ExtensionAttribute"));
        Assert.Equal("Lumyte.Mathematics.Colors", container.Namespace);
        MethodInfo[] getters = container.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
        Assert.NotEmpty(getters);
        Type receiver = getters[0].ReturnType;
        string expectedContainer = receiver.IsGenericType ? receiver.Name[..receiver.Name.IndexOf('`')] + receiver.GetGenericArguments()[0].Name + "NamedColorsExtensions" : receiver.Name + "NamedColorsExtensions";
        Assert.Equal(expectedContainer, container.Name);
        Assert.All(getters, getter =>
        {
            Assert.StartsWith("get_", getter.Name);
            Assert.Equal(receiver, getter.ReturnType);
            Assert.Empty(getter.GetParameters());
        });
        Assert.Empty(type.GetFields(Flags));
        Assert.Empty(type.GetConstructors(Flags));
        Type marker = Assert.Single(group.GetNestedTypes(BindingFlags.Public));
        Assert.True(Name(marker.Name, "<M>$"));
        Assert.True(marker.IsAbstract && marker.IsSealed && marker.IsSpecialName);
        MethodInfo method = Assert.Single(marker.GetMethods(Flags));
        Assert.Equal("<Extension>$", method.Name);
        Assert.True(Attribute(method, "CompilerGeneratedAttribute"));
        Assert.Equal(typeof(void), method.ReturnType);
        Assert.Equal(receiver, Assert.Single(method.GetParameters()).ParameterType);
        Assert.Equal(getters.Select(m => m.Name).Order(), group.GetMethods(Flags).Select(m => m.Name).Order());
        foreach (MethodInfo getter in group.GetMethods(Flags))
        {
            CustomAttributeData attribute = Assert.Single(getter.GetCustomAttributesData(), a => a.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionMarkerAttribute");
            Assert.Equal(marker.Name, Assert.Single(attribute.ConstructorArguments).Value);
        }
    }

    private static void Inspect(Type type, HashSet<Type> visited)
    {
        if (type.Namespace == "Lumyte.Mathematics.Colors" || type.Name == "Color2D")
        {
            Assert.DoesNotContain(type.Name, _forbiddenNames);
            Assert.True(type.IsPublic || type.IsNestedPublic || type.IsGenericParameter, type.ToString());
        }

        if (!visited.Add(type))
        {
            return;
        }

        if (type.HasElementType)
        {
            Inspect(type.GetElementType()!, visited);
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            Inspect(argument, visited);
        }

        if (type.IsGenericParameter)
        {
            foreach (Type constraint in type.GetGenericParameterConstraints())
            {
                Inspect(constraint, visited);
            }
        }
        else if (type.Assembly.GetName().Name!.StartsWith("Lumyte.", StringComparison.Ordinal))
        {
            foreach (Type contract in type.GetInterfaces())
            {
                Inspect(contract, visited);
            }

            if (type.BaseType is { } parent)
            {
                Inspect(parent, visited);
            }
        }
    }
}
