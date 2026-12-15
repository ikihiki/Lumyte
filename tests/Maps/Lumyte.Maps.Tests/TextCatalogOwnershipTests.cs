using System.Collections;
using Lumyte.Graphics.Text;
using Xunit;

namespace Lumyte.Maps.Tests;

/// <summary>Bounded catalog font snapshots do not trust caller enumeration behavior.</summary>
public sealed class TextCatalogOwnershipTests
{
    /// <summary>Only bounded index reads are used and the resulting font stack is immutable.</summary>
    [Fact]
    public void FontSnapshotUsesBoundedIndexes()
    {
        var fonts = new IndexFonts("First");
        var catalog = new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), fonts);
        fonts.Value = "Changed";
        Assert.Equal("First", Assert.Single(catalog.Fonts));
        Assert.Equal(1, fonts.Reads);
    }

    /// <summary>Invalid indexed font values cannot be hidden behind an empty enumerator.</summary>
    /// <param name="font">Invalid font name.</param>
    [Theory]
    [InlineData("")]
    [InlineData(" ")]
    public void IndexedFontValidation(string font) =>
        Assert.Throws<ArgumentException>(() => new MapLibreTextCatalog(new Dictionary<string, TextLayout2D>(), new IndexFonts(font)));

    /// <summary>Preparation forwards only its captured font stack to application code.</summary>
    [Fact]
    public void PreparationSnapshotsBeforeBackend()
    {
        var fonts = new IndexFonts("First");
        var catalog = MapLibreTextCatalog.Prepare([], fonts, (_, _, _, _, _) => throw new InvalidOperationException());
        fonts.Value = "Changed";
        Assert.Equal("First", Assert.Single(catalog.Fonts));
        Assert.Equal(1, fonts.Reads);
    }

    private sealed class IndexFonts(string value) : IReadOnlyList<string>
    {
        public string Value { get; set; } = value;

        public int Reads { get; private set; }

        public int Count => 1;

        public string this[int index]
        {
            get
            {
                Assert.Equal(0, index);
                Reads++;
                return Value;
            }
        }

        public IEnumerator<string> GetEnumerator() => throw new InvalidOperationException("Caller enumeration must not run.");

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
