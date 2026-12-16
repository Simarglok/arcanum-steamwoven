using Arcanum.Data.Area;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaLifeBars.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (int Health, string HealthText, int Fatigue, string FatigueText, bool Poisoned)? HoverBarsForSelfTest =>
        _hoverPanel?.Visible == true ? _hoverBars?.ValuesForSelfTest : null;
}
