using Arcanum.Data.Area;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerAreaCombatHud.cs; the game names none of them.
public partial class ViewerToolsApp
{
    /// <summary>Presses and releases the end-turn button as the pointer would (the smoke); false when the button is not drawn.</summary>
    internal bool EndTurnClickForSelfTest()
    {
        if (_combatHud is not { EndTurnShownForSelfTest: true } hud) return false;
        hud.EndTurnClickForSelfTest();
        return true;
    }
}
