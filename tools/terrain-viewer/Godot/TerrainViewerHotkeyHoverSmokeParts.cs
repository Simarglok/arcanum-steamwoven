using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Hotkeys;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerHotkeyHover.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>ARC-UI-108: the texts the item window shown now draws (the name and every non-empty line after it, 0x554F10); 0 when none is shown.</summary>
    internal int ItemWindowTextsForSelfTest => _messageLog.Shown is { Kind: AreaMessageKind.Item, ItemLines: var lines }
        ? 1 + (lines is null ? 0 : new[] { lines.Speed, lines.Second, lines.Third, lines.ThirdRight, lines.Weight, lines.HitPoints }.Count(text => text.Length > 0)) : 0;

    /// <summary>ARC-UI-108: the lines of the item window shown now (null none, or the item's facts were not known).</summary>
    internal AreaItemLines? ItemWindowLinesForSelfTest => _messageLog.Shown is { Kind: AreaMessageKind.Item } entry ? entry.ItemLines : null;
}
