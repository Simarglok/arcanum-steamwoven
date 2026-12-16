using Arcanum.Session;
using Arcanum.Data.Area;
using Arcanum.Data.Combat;
using Arcanum.Simulation.Combat;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaHoverWindow.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>The object window the message window shows now for the hovered object (null none).</summary>
    internal AreaMessageEntry? HoverWindowForSelfTest => HoverWindowShown ? _hoverWindowEntry : null;

    internal (int Health, string HealthText, int Fatigue, string FatigueText, bool Poisoned)? HoverWindowBarsForSelfTest =>
        _hoverWindowBars is { } bars && IsInstanceValid(bars) ? bars.ValuesForSelfTest : null;
}
