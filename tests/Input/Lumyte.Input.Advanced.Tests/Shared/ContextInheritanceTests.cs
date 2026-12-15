using Lumyte.Input.Abstractions;
using Lumyte.Input.Actions;
using static Lumyte.Input.Actions.Compose;

namespace Lumyte.Input.Advanced.Tests;

/// <summary>Verifies nested context definitions, inheritance and persistence.</summary>
public sealed partial class ContextInheritanceTests
{
    private static ActionProfile NestedProfile() => Profile()[Profile.Contexts()[
        Context(id: "base")[
            Context.Actions()[Action("jump", ActionValueKind.Button)],
            Context.Bindings()[Binding(id: "base-key", actionId: "jump", control: InputControl.ForKey(Key.Space))],
            Context.Recognitions()[Recognition(id: "hold", kind: RecognitionKind.Hold, actions: ["jump"], window: TimeSpan.FromSeconds(1))]],
        Context(id: "game", parentId: "base")]].Build();

    private static InputRecord Record(ulong sequence, Key key, bool down) => new(new InputDeviceId(1), sequence, TimeSpan.Zero, new KeyData(key, down, false));
}
