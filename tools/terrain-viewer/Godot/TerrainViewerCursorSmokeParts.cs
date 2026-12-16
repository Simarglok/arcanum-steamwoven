using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerCursor.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal int CursorArtForSelfTest => _cursorArt;

    internal (int Art, int Frame)? CursorShownForSelfTest => _cursorShown;

    internal Godot.Input.CursorShape CursorShapeSetForSelfTest => _cursorShapeSet;

    internal string? CursorHeldShownForSelfTest => _cursorHeldShown;

    /// <summary>Self-test: the cursor clock stands at <paramref name="at"/> ms and the shown art's animation starts there.</summary>
    internal void SetCursorClockForSelfTest(ulong? at, bool restart = false)
    {
        _cursorClockForSelfTest = at;
        if (restart && at is { } now) _cursorSince = now;
    }

    /// <summary>Synthetic cursor art for the self-test: a 2 × 2 frame for each art, the spell cursor three frames at 10 fps.</summary>
    private static AreaCursorContent SyntheticCursorContent() => new(AreaCursorArt.ArtNumbers.ToDictionary(number => number,
        number => new AreaInterfaceArtLoad(number, AreaInterfaceArtStatus.Ready, $"synthetic {number}",
            Enumerable.Range(0, number == AreaCursorArt.Spell ? 3 : 1).Select(i => new AreaInterfaceFrame(2, 2, [.. Enumerable.Repeat((byte)(40 * i + 80), 16)], 1, 1)).ToArray(),
            "synthetic", 10)), "synthetic");
}
