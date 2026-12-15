using System.Reflection;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Guards the consumer-visible color surface against backend helper exposure.</summary>
public sealed partial class PublicColorApiTests
{
    internal static bool IsNamedColorMetadata(Type type)
    {
        const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
        bool Attribute(MemberInfo member, string name) => member.GetCustomAttributesData().Any(a => a.AttributeType.FullName == "System.Runtime.CompilerServices." + name);
        bool GeneratedName(string name, string prefix) => name.StartsWith(prefix, StringComparison.Ordinal) && name.Length == prefix.Length + 32 && name[prefix.Length..].All(char.IsAsciiHexDigitUpper);
        if (!type.IsNestedPublic || !type.IsSealed || !type.IsSpecialName || type.IsGenericType || type.BaseType != typeof(object))
        {
            return false;
        }

        if (GeneratedName(type.Name, "<G>$") && type.DeclaringType is { } container && NamedColorExtensionTests.IsContainer(container))
        {
            Assert.True(Attribute(container, "ExtensionAttribute"));
            Assert.True(Attribute(type, "ExtensionAttribute"));
            Assert.Empty(type.GetFields(Flags));
            Assert.Empty(type.GetConstructors(Flags));
            Type marker = Assert.Single(type.GetNestedTypes(BindingFlags.Public));
            Assert.True(IsNamedColorMetadata(marker));
            MethodInfo[] implementations = container.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly);
            Assert.Equal(implementations.Select(m => m.Name).Order(), type.GetMethods(Flags).Select(m => m.Name).Order());
            foreach (MethodInfo method in type.GetMethods(Flags))
            {
                CustomAttributeData attribute = Assert.Single(method.GetCustomAttributesData(), a => a.AttributeType.FullName == "System.Runtime.CompilerServices.ExtensionMarkerAttribute");
                Assert.Equal(marker.Name, Assert.Single(attribute.ConstructorArguments).Value);
                Assert.Empty(method.GetParameters());
                Assert.Equal(Assert.Single(implementations, m => m.Name == method.Name).ReturnType, method.ReturnType);
            }

            return true;
        }

        if (GeneratedName(type.Name, "<M>$") && type.DeclaringType is { } group && GeneratedName(group.Name, "<G>$") && group.DeclaringType is { } owner && NamedColorExtensionTests.IsContainer(owner))
        {
            Assert.True(type.IsAbstract);
            Assert.True(Attribute(group, "ExtensionAttribute"));
            Assert.Empty(type.GetFields(Flags));
            Assert.Empty(type.GetProperties(Flags));
            Assert.Empty(type.GetConstructors(Flags));
            Assert.Empty(type.GetNestedTypes(Flags));
            MethodInfo marker = Assert.Single(type.GetMethods(Flags));
            Assert.Equal("<Extension>$", marker.Name);
            Assert.True(marker.IsPublic && marker.IsStatic && !marker.IsGenericMethod);
            Assert.True(Attribute(marker, "CompilerGeneratedAttribute"));
            Assert.Equal(typeof(void), marker.ReturnType);
            Type receiver = Assert.Single(NamedColorExtensionTests.ReceiverMatrix(), pair => pair.Value == owner.Name).Key;
            Assert.Equal(receiver, Assert.Single(marker.GetParameters()).ParameterType);
            return true;
        }

        return false;
    }

    private static void AssertPublic(Type type)
    {
        if (type.HasElementType)
        {
            AssertPublic(type.GetElementType()!);
            return;
        }

        if (type.IsGenericParameter)
        {
            return;
        }

        Assert.True(type.IsPublic || type.IsNestedPublic, type.FullName);
        Assert.DoesNotContain("Rational", type.Name);
        Assert.NotEqual("ColorPixelFormat", type.Name);
        Assert.DoesNotContain("TypedPixelLayout", type.Name);
        foreach (Type argument in type.GetGenericArguments())
        {
            AssertPublic(argument);
        }
    }
}
