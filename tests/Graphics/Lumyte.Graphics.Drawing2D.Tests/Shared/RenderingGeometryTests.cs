using System.Numerics;
using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Drawing2D.Tests;

/// <summary>Checks geometric coverage and numerical contracts independently of the GPU shaders.</summary>
public sealed partial class RenderingGeometryTests
{
    private static DrawingTargetInfo2D Target()
    {
        var description = new TextureDesc { Width = 512, Height = 512, Format = TextureFormat.Rgba8Srgb, Usage = TextureUsage.RenderAttachment };
        return new DrawingTargetInfo2D { Description = description };
    }

    private static List<PathFlattening2D.Contour> Line(Vector2 start, Vector2 end)
    {
        var path = new PathBuilder2D();
        path.MoveTo(start);
        path.LineTo(end);
        return PathFlattening2D.Flatten(path.Build(), Matrix3x2.Identity);
    }

    private static float DistanceToPolyline(Vector2 point, IReadOnlyList<Vector2> polyline)
    {
        float minimum = float.PositiveInfinity;
        for (int i = 1; i < polyline.Count; i++)
        {
            Vector2 start = polyline[i - 1];
            Vector2 delta = polyline[i] - start;
            float lengthSquared = delta.LengthSquared();
            float t = lengthSquared == 0 ? 0 : Math.Clamp(Vector2.Dot(point - start, delta) / lengthSquared, 0, 1);
            minimum = MathF.Min(minimum, Vector2.Distance(point, start + (delta * t)));
        }

        return minimum;
    }

    private static bool Contains(IReadOnlyList<Vector4> triangles, Vector2 point)
    {
        for (int i = 0; i < triangles.Count; i += 3)
        {
            Vector2 a = new(triangles[i].X, triangles[i].Y);
            Vector2 b = new(triangles[i + 1].X, triangles[i + 1].Y);
            Vector2 c = new(triangles[i + 2].X, triangles[i + 2].Y);
            float ab = Cross(b - a, point - a);
            float bc = Cross(c - b, point - b);
            float ca = Cross(a - c, point - c);
            if ((ab >= 0 && bc >= 0 && ca >= 0) || (ab <= 0 && bc <= 0 && ca <= 0))
            {
                return true;
            }
        }

        return false;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);

    private sealed class UnusedSamplerReference : IGpuRef<IGraphicsSampler>
    {
        public ulong Count => 1;

        public IGpuRef<IGraphicsSampler> GetElement(ulong index) => throw new InvalidOperationException("Solid paint compilation must not use sampler references.");
    }

    private sealed class RejectingArgumentTable : IArgumentTable
    {
        public uint TextureCapacity => 0;

        public uint SamplerCapacity => 0;

        public uint BufferCapacity => 0;

        public IGpuRef<IGraphicsTextureView> WriteTexture(uint slot, IGraphicsTextureView view) => throw new InvalidOperationException("Solid paint must not bind textures.");

        public IGpuRef<IGraphicsSampler> WriteSampler(uint slot, IGraphicsSampler sampler) => throw new InvalidOperationException("Solid paint must not bind samplers.");

        public IGpuRef<T> WriteBuffer<T>(uint slot, BufferSlice<T> range, ShaderBufferAccess access = ShaderBufferAccess.ReadOnly)
            where T : unmanaged => throw new InvalidOperationException("Paint compilation must not bind buffers.");

        public IGpuRef<T> WriteBuffer<T>(uint slot, ShaderDataSlice<T> range)
            where T : struct, IShaderArguments => throw new InvalidOperationException("Paint compilation must not bind buffers.");

        public void ReleaseTexture(uint slot) => throw new InvalidOperationException("Paint compilation must not release textures.");

        public void ReleaseSampler(uint slot) => throw new InvalidOperationException("Paint compilation must not release samplers.");

        public void ReleaseBuffer(uint slot) => throw new InvalidOperationException("Paint compilation must not release buffers.");

        public void Dispose()
        {
        }
    }
}
