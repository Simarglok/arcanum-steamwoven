using Arcanum.Presentation;
using Arcanum.Simulation.Technology;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

/// <summary>ARC-DEV-4720: what the smoke stages and the self-test read from <see cref="AreaSchematicsPanel"/>; kept out of the player's game.</summary>
internal static class AreaSchematicsPanelProbes
{
    internal static string TextForSelfTest(this AreaSchematicsPanel self) => self._body.GetParsedText();

    internal static string MessageForSelfTest(this AreaSchematicsPanel self) => self._message.Text;
}
