using Arcanum.Simulation.Movement;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-WORLD-021: native observation of a window jump in map mode. When the map has an Open window step reachable
// from its spawn over the whole-map step evidence, the actor stands on its near side and the stick steps across:
// the step takes the vault time, the vault ART is drawn mid-jump, and the actor ends on the far side. A map without
// such a window reports that and passes nothing.
public partial class TerrainViewerApp
{
}
