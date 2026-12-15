namespace Lumyte.Documentation.Tests.Signals;

/// <summary>Guards independent state ownership and graphics-independent preview APIs.</summary>
public sealed partial class SignalHostTests
{
    private static bool RequiresGraphics(Type type)
    {
        return type.Namespace?.StartsWith("Lumyte.Graphics", StringComparison.Ordinal) == true
            || (type.HasElementType && RequiresGraphics(type.GetElementType()!))
            || (type.IsGenericType && type.GetGenericArguments().Any(RequiresGraphics));
    }
}
