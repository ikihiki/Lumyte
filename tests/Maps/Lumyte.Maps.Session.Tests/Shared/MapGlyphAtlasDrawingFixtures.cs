using System.Text;
using Lumyte.Graphics.Abstractions;
using Lumyte.Maps.Mvt;
using Lumyte.Resources;
using Xunit;

namespace Lumyte.Maps.Session.Tests;

/// <summary>Decoded PBF alpha bytes reach existing native SDF rendering under actual consuming submission pins.</summary>
public sealed partial class MapVisualTests
{
    private static MapLibreGlyphRange GlyphAtlasRange()
    {
        byte[] Field(int number, byte[] value) => GlyphAtlasJoin(GlyphAtlasVarint((uint)((number << 3) | 2)), GlyphAtlasVarint((uint)value.Length), value);
        byte[] Number(int number, uint value) => GlyphAtlasJoin(GlyphAtlasVarint((uint)(number << 3)), GlyphAtlasVarint(value));
        byte[] Glyph(uint id, double low, double high)
        {
            byte[] bitmap = new byte[256];
            for (int y = 0; y < 16; y++)
            {
                for (int x = 0; x < 16; x++)
                {
                    double distance = Math.Min(Math.Min(x + 0.5 - low, high - (x + 0.5)), Math.Min(y + 0.5 - low, high - (y + 0.5)));
                    bitmap[(y * 16) + x] = (byte)Math.Clamp(Math.Round((0.75 + (distance / 8)) * 255), 0, 255);
                }
            }

            return GlyphAtlasJoin(Number(1, id), Field(2, bitmap), Number(3, 10), Number(4, 10), Number(5, 0), Number(6, 0), Number(7, 10));
        }

        byte[] bytes = Field(1, GlyphAtlasJoin(Field(1, Encoding.UTF8.GetBytes("Test Glyphs")), Field(2, Encoding.UTF8.GetBytes("0-255")), Field(3, Glyph(65, 4, 12)), Field(3, Glyph(66, 6, 10))));
        return MapLibreGlyphDecoder.Decode(bytes, "Test Glyphs", 0, new("glyph-gpu"));
    }

    private static async Task<MapSpriteAtlasOwner> UploadGlyphAtlasAsync(IGraphicDevice device, MapLibreGlyphAtlas atlas)
    {
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => MapLibreGlyphUpload.StartAsync(device, atlas, 1048576, cancelled.Token));
        await Assert.ThrowsAsync<InvalidOperationException>(() => MapLibreGlyphUpload.StartAsync(device, atlas, 1));
        await using (MapLibreGlyphUpload abandoned = await MapLibreGlyphUpload.StartAsync(device, atlas, 1048576))
        {
            await abandoned.DisposeAsync();
            await abandoned.DisposeAsync();
            await Assert.ThrowsAsync<ObjectDisposedException>(() => abandoned.CompleteAsync());
        }

        await using MapLibreGlyphUpload upload = await MapLibreGlyphUpload.StartAsync(device, atlas, 1048576);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => upload.CompleteAsync(cancelled.Token));
        MapSpriteAtlasOwner owner = await upload.CompleteAsync();
        await Assert.ThrowsAsync<ObjectDisposedException>(() => upload.CompleteAsync());
        return owner;
    }

    private static byte[] GlyphAtlasJoin(params byte[][] parts) => parts.SelectMany(part => part).ToArray();

    private static byte[] GlyphAtlasVarint(uint value)
    {
        var bytes = new List<byte>();
        do
        {
            byte current = (byte)(value & 127);
            value >>= 7;
            bytes.Add(value == 0 ? current : (byte)(current | 128));
        }
        while (value != 0);
        return bytes.ToArray();
    }

    private sealed class GlyphAtlasStage : IResourceSourceStage<MapTileContent>
    {
        public ValueTask<MapTileContent> BuildAsync(ResourceBuildContext context, CancellationToken cancellationToken)
        {
            var first = new MapTileFeature(1, MapGeometryType.Point, [new([new(400, 512)], false)], [new("glyph", "g65")]);
            var second = new MapTileFeature(2, MapGeometryType.Point, [new([new(640, 512)], false)], [new("glyph", "g66")]);
            return ValueTask.FromResult(new MapTileContent([new("poi", 1024, [first, second])], "v1", 65536, 65536));
        }

        public ValueTask ReleaseAsync(MapTileContent resource) => ValueTask.CompletedTask;
    }
}
