using Arcanum.Data.Area;
using Arcanum.Presentation.Hud;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Goals;
using Arcanum.Simulation.Movement;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members of the item on the game cursor (ViewerCursorItem.cs); the game names none of them.
public partial class ViewerToolsApp
{
    internal string? GameCursorItemForSelfTest => _gameCursorItem?.Item;

    internal int? GameCursorCountForSelfTest => _gameCursorItem?.Count;

    internal string? HeldThrowNoticeForSelfTest => _heldThrowNotice;
}
