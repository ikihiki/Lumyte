# FakeInput

An abstraction-only ordered acquisition source for CPU tests. It implements
`IOrderedInputSource` and references only `Lumyte.Input.Abstractions`.

The fake queues normalized data and immutable acquisition metadata. Production
`InputSystem`, processors, actions and diagnostics still perform all state
transitions and validation under test. The fake does not emulate physical input,
OS window dispatch, IME, presentation, persistence or an application owner loop.

- Initialize through the production input system or a test registry.
- Add normalized events by device index in acquisition order. `Add()` publishes
  an empty boundary without inventing a physical event.
- Peek returns the same immutable batch until acknowledged. Commit is ordered;
  repeating the last acknowledgment is harmless.
- Shutdown stops acquisition while keeping pending batches available for drain.
  Abort explicitly discards them. Successfully registered devices remain
  registry-owned even after source disposal; a rejected registration stays
  source-owned.
- Ordered devices reject per-device polling so a wrong processing path cannot
  silently change acquisition order.

Self-tests live in `Lumyte.Tests.FakeInput.Tests`. Input ordering, scoped clock,
virtual-device ownership, window-scoped actions and inspection tests live in
`Lumyte.Input.Advanced.Tests/Cpu`, not UI end-to-end integration.

`UI.IntegrationTests/OrderedFixture.cs` is a thin window-mapping adapter. Its
platform interfaces do not leak into the common fake. The actual managed platform acquisition buffer is tested in
`Lumyte.Platform.Input.Tests` with simulated window state and the production
`BufferedInputSource.cs`, not a fake replacement of the subject.

Actual host lifecycle, OS/backend and settings-persistence integrations retain their original
subjects and assertions; substituting the object under test with a fake would
remove coverage rather than reduce infrastructure dependencies.
