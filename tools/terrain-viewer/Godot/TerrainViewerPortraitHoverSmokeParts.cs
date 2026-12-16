using Arcanum.Data.Area;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerPortraitHover.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>How many portrait hovers described a follower (the entry's examine, once each).</summary>
    internal int PortraitHoversForSelfTest => _portraitHoversForSelfTest;

    /// <summary>The follower the portrait hover describes now (null none).</summary>
    internal AreaObjectKey? PortraitHoverKeyForSelfTest => _portraitHoverKey;
}
