using System.Numerics;
using Lumyte.Graphics.Drawing2D;

namespace Lumyte.Tests;

/// <summary>Captures the public test contract for retained content reuse.</summary>
/// <param name="Node">The opaque placement identity.</param>
/// <param name="Content">The retained recording reference.</param>
/// <param name="ContentRevision">The captured recording revision.</param>
/// <param name="ViewportBounds">The captured viewport, if present.</param>
/// <param name="Visible">Whether this placement is visible.</param>
/// <param name="Transform">The captured placement transform.</param>
public readonly record struct DrawingSceneObservation2D(DrawingNodeId2D Node, DrawList2D Content, ulong ContentRevision, Rect2D? ViewportBounds, bool Visible, Matrix3x2 Transform);
