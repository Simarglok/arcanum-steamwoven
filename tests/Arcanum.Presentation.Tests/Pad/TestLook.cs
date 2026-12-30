using Arcanum.Presentation.Pad;

namespace Arcanum.Presentation.Tests.Pad;

/// <summary>The look the pages of a test are laid out for; the usual one unless the test says otherwise.</summary>
internal static class TestLook
{
    [ThreadStatic] private static PadLook? _now;

    public static PadLook Now => _now ?? PadLook.Usual;

    public static void With(PadLook look, Action test)
    {
        _now = look;
        try { test(); } finally { _now = null; }
    }
}
