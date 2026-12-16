using Arcanum.Data.Area;
using Arcanum.Session;
using Arcanum.Simulation.Ai;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-DEV-4425: the smoke and probe members that were in TerrainViewerGuardWitnesses.cs; the game names none of them.
public partial class ViewerToolsApp
{
    internal (string Why, string Entity, string Actor, GuardWitnessMode Mode, Loudness Loudness, int Witnesses)? LastGuardWitnessesForSelfTest => _lastGuardWitnessesForSelfTest;
}
