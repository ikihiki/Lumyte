using Xunit;

namespace Lumyte.UI.Application.Tests;

/// <summary>Checks the compiled public application dependency graph after removal of the drawing-specific color type.</summary>
public sealed partial class RemovedColorPublicApiTests
{
    private const string RemovedType = "Lumyte.Graphics.Drawing2D.Color2D";

    private static void InspectType(Type type, HashSet<Type> inspected)
    {
        Assert.NotEqual(RemovedType, type.FullName);
        Assert.NotEqual("Color2D", type.Name);
        if (!inspected.Add(type))
        {
            return;
        }

        if (type.HasElementType)
        {
            InspectType(type.GetElementType()!, inspected);
        }

        foreach (Type argument in type.GetGenericArguments())
        {
            InspectType(argument, inspected);
        }

        if (type.IsGenericParameter)
        {
            foreach (Type constraint in type.GetGenericParameterConstraints())
            {
                InspectType(constraint, inspected);
            }
        }
        else if (type.Assembly.GetName().Name!.StartsWith("Lumyte.", StringComparison.Ordinal))
        {
            if (type.BaseType is { } parent)
            {
                InspectType(parent, inspected);
            }

            foreach (Type contract in type.GetInterfaces())
            {
                InspectType(contract, inspected);
            }
        }
    }
}
