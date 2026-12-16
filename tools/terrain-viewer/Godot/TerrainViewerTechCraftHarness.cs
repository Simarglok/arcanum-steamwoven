using Arcanum.Data.Technology;
using Arcanum.Session;
using Arcanum.Simulation.Combat;
using Arcanum.Simulation.Items;
using Arcanum.Simulation.Movement;
using Arcanum.Simulation.Technology;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-362: the technology smoke harness. The steps a technology check on the player's data needs, written once so the stage "tech-craft" and the
// stages and checks that follow it (the status table of the technology audit, ARC-RES-104 T-b) share them: wait for the schematic data of the module, give
// the hero unspent points, buy a degree on the sheet's tech page (the sheet's own + press), put a component item in the pack (the session creates it by
// prototype, the hero picks it up), assemble a learned schematic through the schematic window (its own button, its own session call), list what the hero
// holds, and damage or heal the hero. Every step Requires its own effect, so a stage built from them cannot pass on a step that did nothing. Prints no game text.
public partial class TerrainViewerApp
{
}
