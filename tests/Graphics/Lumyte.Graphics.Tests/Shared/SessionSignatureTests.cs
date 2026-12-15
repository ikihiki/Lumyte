using Lumyte.Graphics.Abstractions;

namespace Lumyte.Graphics.Tests;

/// <summary>Verifies bounded retained keys and canonical input encoding.</summary>
public sealed partial class SessionSignatureTests
{
    private sealed class ConstantBucket : IEqualityComparer<SessionSignature>
    {
        public bool Equals(SessionSignature x, SessionSignature y) => x == y;

        public int GetHashCode(SessionSignature obj) => 0;
    }
}
