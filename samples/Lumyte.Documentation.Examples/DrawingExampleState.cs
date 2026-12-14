using System.Numerics;
using Lumyte.Mathematics.Colors;

namespace Lumyte.Documentation.Examples;

/// <summary>Observable state used by the documented scenarios and browser status display.</summary>
/// <param name="Position">Current logical position.</param>
/// <param name="Color">Current encoded color.</param>
/// <param name="Revision">Number of accepted input changes.</param>
public readonly record struct DrawingExampleState(Vector2 Position, SRgba<float> Color, int Revision);
