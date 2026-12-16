using Arcanum.Data.Lighting;
using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-012 native observation in the cave: after the transfer the cave's own map-default scheme is
// applied, and terrain and bodies around its stationary lights read back as source × composed light / 255
// at pixels where the lights change the colour visibly beyond the plain ambient. Then one more hour: the
// lights (flags 0, own colour) keep their lattice and terrain is re-observed over the new ambient.
public partial class TerrainViewerApp
{
}
