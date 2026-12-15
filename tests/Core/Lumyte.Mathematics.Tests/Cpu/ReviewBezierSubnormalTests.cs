using Lumyte.Mathematics.Geometry;
using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Regressions for review comment 4552218565: interpolation must not discard subnormal coordinates.</summary>
public sealed partial class ReviewBezierSubnormalTests
{
    /// <summary>Every supported IEEE storage type retains constant and unequal tiny coordinates.</summary>
    /// <param name="precision">The IEEE storage type.</param>
    [Theory]
    [InlineData("double")]
    [InlineData("float")]
    [InlineData("Half")]
    public void IeeeSubnormalCoordinatesSurviveEvaluation(string precision)
    {
        if (precision == "double")
        {
            CheckEvaluation(double.Epsilon, double.MaxValue);
        }
        else if (precision == "float")
        {
            CheckEvaluation(float.Epsilon, float.MaxValue);
        }
        else
        {
            CheckEvaluation(Half.Epsilon, Half.MaxValue);
        }
    }

    /// <summary>Nonflat curves really subdivide while retaining a constant tiny coordinate.</summary>
    /// <param name="precision">The IEEE storage type.</param>
    [Theory]
    [InlineData("double")]
    [InlineData("float")]
    [InlineData("Half")]
    public void NonflatSubdivisionRetainsSubnormalAxis(string precision)
    {
        if (precision == "double")
        {
            CheckSubdivision(double.Epsilon);
        }
        else if (precision == "float")
        {
            CheckSubdivision(float.Epsilon);
        }
        else
        {
            CheckSubdivision(Half.Epsilon);
        }
    }

    /// <summary>The exact decimal branch keeps its existing smallest-coordinate behavior.</summary>
    [Fact]
    public void DecimalTinyConstantRemainsExact()
    {
        var point = new Point2D<decimal>(0.0000000000000000000000000001m, 0);
        Assert.Equal(point, Geometry2D.EvaluateQuadraticBezier(point, point, point, 0.5m));
        Assert.Equal(point, Geometry2D.EvaluateCubicBezier(point, point, point, point, 0.5m));
    }

    /// <summary>Unequal subnormals require more than an equal-component shortcut.</summary>
    [Fact]
    public void UnequalSubnormalCoordinatesRoundOnlyAfterWeighting()
    {
        CheckUnequal(double.Epsilon);
        CheckUnequal(float.Epsilon);
        CheckUnequal(Half.Epsilon);
    }

    /// <summary>Ordinary IEEE inputs retain the established weighted-operation rounding.</summary>
    [Fact]
    public void OrdinaryCoordinatesRetainWeightedRounding()
    {
        var start = new Point2D<double>(0.1, 100.3);
        var control = new Point2D<double>(1.7, -9.8);
        var end = new Point2D<double>(2.9, 21.4);
        double amount = 0.3;
        double inverse = 1 - amount;
        var first = new Point2D<double>((start.X * inverse) + (control.X * amount), (start.Y * inverse) + (control.Y * amount));
        var second = new Point2D<double>((control.X * inverse) + (end.X * amount), (control.Y * inverse) + (end.Y * amount));
        var expected = new Point2D<double>((first.X * inverse) + (second.X * amount), (first.Y * inverse) + (second.Y * amount));
        Assert.Equal(expected, Geometry2D.EvaluateQuadraticBezier(start, control, end, amount));
    }

    /// <summary>Reference-containing decimal-backed numbers also preserve a constant coordinate.</summary>
    [Fact]
    public void ManagedTinyConstantRemainsExact()
    {
        Type scalar = typeof(CustomNumberGeometryTests).GetNestedType("ManagedDecimal", System.Reflection.BindingFlags.NonPublic)!;
        System.Reflection.MethodInfo method = typeof(ReviewBezierSubnormalTests).GetMethod(nameof(CheckManagedConstant), System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!;
        method.MakeGenericMethod(scalar).Invoke(null, null);
    }
}
