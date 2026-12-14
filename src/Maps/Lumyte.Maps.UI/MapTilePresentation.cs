using System.Numerics;
using Lumyte.UI;

namespace Lumyte.Maps.UI;

/// <summary>Completed presentation statistics with no outstanding resource borrows.</summary>
/// <param name="Camera">View at capture.</param>
/// <param name="Transform">UI placement in target pixels.</param>
/// <param name="Size">Logical element size.</param>
/// <param name="Tiles">Completion counters without image references.</param>
/// <param name="Captured">Start of tile capture in stopwatch ticks.</param>
/// <param name="CaptureMilliseconds">Duration of tile capture.</param>
/// <param name="AllocatedBytes">Managed allocations during tile capture on the owner.</param>
/// <param name="Timing">Host submission and completion timing.</param>
public readonly record struct MapTilePresentation(MapCamera Camera, Matrix3x2 Transform, Vector2 Size, MapTileFrame Tiles, long Captured, double CaptureMilliseconds, long AllocatedBytes, UiImageLayerTiming Timing);
