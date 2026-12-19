using Lumyte.Graphics.Abstractions;
using Lumyte.UI;
using static Lumyte.UI.CoreCompose;
using static Lumyte.UI.Media.Compose;

const int Width = 96;
const int Height = 64;
var pixels = new byte[Width * Height * 4];
for (int y = 0; y < Height; y++)
{
    for (int x = 0; x < Width; x++)
    {
        bool mountain = y > 52 - Math.Abs(x - 35) && y > 28;
        bool sun = ((x - 73) * (x - 73)) + ((y - 15) * (y - 15)) < 64;
        int index = ((y * Width) + x) * 4;
        pixels[index] = sun ? (byte)250 : mountain ? (byte)8 : (byte)182;
        pixels[index + 1] = sun ? (byte)202 : mountain ? (byte)127 : (byte)226;
        pixels[index + 2] = sun ? (byte)96 : mountain ? (byte)112 : (byte)237;
        pixels[index + 3] = 255;
    }
}

var texture = new PreviewTexture2D(Width, Height, TextureFormat.Rgba8Srgb, pixels, FilterMode.Linear);
return UiPreview.WithImage(texture, source =>
    Image(source: source, width: 240, height: 150, automationName: "風景",
        with: [Align.Center()]));
