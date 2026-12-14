using Lumyte.Input.Abstractions;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies context trees and definition references across construction, runtime and persistence.</summary>
public sealed partial class ContextTreeTests
{
    private static InputRecord Record(ulong sequence, Key key, bool down) => new(new InputDeviceId(1), sequence, TimeSpan.Zero, new KeyData(key, down, false));
}
