using System.Numerics;
using System.Reflection;
using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Protects the actual exported geometry boundary, not friend-assembly accessibility.</summary>
public sealed partial class PublicGeometryApiTests
{
    /// <summary>Checks every exported type and recursively follows public signature type graphs.</summary>
    [Fact]
    public void ExportedSignaturesDoNotLeakImplementationUtilities()
    {
        Assembly assembly = typeof(Point2D<>).Assembly;
        Type[] exported = assembly.GetExportedTypes();
        Assert.Contains(typeof(Geometry2D), exported);
        Assert.Contains(typeof(Geometry3D), exported);
        var visited = new HashSet<Type>();
        foreach (Type type in exported)
        {
            InspectType(type, visited);
            InspectMembers(type, visited);
        }

        Type[] utilities = exported.Where(type => type.Namespace == typeof(Geometry2D).Namespace && type.IsClass && type.IsAbstract && type.IsSealed).ToArray();
        Assert.Equal(new[] { typeof(Geometry2D), typeof(Geometry3D) }.OrderBy(type => type.FullName), utilities.OrderBy(type => type.FullName));
        Assert.Equal(new[] { typeof(Geometry2D.IStreamingPointSink) }, exported.Where(type => type.DeclaringType == typeof(Geometry2D)));
        Assert.DoesNotContain(exported, type => type.DeclaringType == typeof(Geometry3D));
    }

    /// <summary>Checks flattening mutates the caller's struct sink and appends only endpoints.</summary>
    [Fact]
    public void StreamingStructSinkRetainsStateAcrossCurves()
    {
        CountingSink sink = default;
        Geometry2D.AppendFlattenedQuadraticBcl(Vector2.Zero, Vector2.UnitX, new Vector2(2, 0), 0.1f, ref sink, 10);
        Assert.Equal(1, sink.Count);
        Assert.Equal(new Vector2(2, 0), sink.Last);

        Geometry2D.AppendFlattenedCubicBcl(new Vector2(2, 0), new Vector2(3, 0), new Vector2(4, 0), new Vector2(5, 0), 0.1f, ref sink, 10);
        Assert.Equal(2, sink.Count);
        Assert.Equal(new Vector2(5, 0), sink.Last);
    }
}
