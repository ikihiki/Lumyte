# Physical presentation benchmark contracts

This opt-in GPU suite contains the desktop/browser/native presentation oracles
formerly compiled into UI.Benchmark.Tests.Gpu. Its assertions and capability
gates are unchanged; fixtures are imported from UI.Benchmark.Shared.

These tests are not ordinary UI lowering tests and are not substitutes for
Fake2D CPU verification. They need the explicitly requested native/browser
presentation environment. The required software GPU CI lanes do not select this
project as a native build root.
