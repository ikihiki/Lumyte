using Xunit;

namespace Lumyte.Mathematics.Tests;

/// <summary>Regressions for review 4558173316: exact negative toe results must not round into valid black.</summary>
public sealed partial class ReviewNegativeToeTests
{
    /// <summary>Every RGB channel rejects negative exact results in either extrapolation direction.</summary>
    /// <param name="precision">The IEEE component precision.</param>
    [Theory]
    [InlineData("half")]
    [InlineData("float")]
    [InlineData("double")]
    public void NegativeExactToeIsRejected(string precision)
    {
        switch (precision)
        {
            case "half": CheckNegative<Half, Half>(); break;
            case "float": CheckNegative<float, float>(); break;
            case "double": CheckNegative<double, double>(); break;
            default: throw new ArgumentOutOfRangeException(nameof(precision));
        }
    }

    /// <summary>Narrower result precisions cannot hide an exact negative source value.</summary>
    [Fact]
    public void NarrowerResultPrecisionStillRejectsNegativeExactToe()
    {
        CheckNegative<double, float>();
        CheckNegative<float, Half>();
    }

    /// <summary>Nonnegative exact values may still round to zero, and valid extrapolation remains supported.</summary>
    /// <param name="precision">The IEEE component precision.</param>
    [Theory]
    [InlineData("half")]
    [InlineData("float")]
    [InlineData("double")]
    public void NonnegativeToeBehaviorIsPreserved(string precision)
    {
        switch (precision)
        {
            case "half": CheckNonnegative<Half>(); break;
            case "float": CheckNonnegative<float>(); break;
            case "double": CheckNonnegative<double>(); break;
            default: throw new ArgumentOutOfRangeException(nameof(precision));
        }
    }

    /// <summary>General decoding must not hide an exact negative linear result through result underflow.</summary>
    /// <param name="precision">The IEEE result precision.</param>
    [Theory]
    [InlineData("half")]
    [InlineData("float")]
    [InlineData("double")]
    public void NonToeNegativeResultIsRejected(string precision)
    {
        switch (precision)
        {
            case "half": CheckNonToe<Half>(); break;
            case "float": CheckNonToe<float>(); break;
            case "double": CheckNonToe<double>(); break;
            default: throw new ArgumentOutOfRangeException(nameof(precision));
        }
    }
}
