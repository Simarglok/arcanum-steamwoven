using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using GamepadLab.Core;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-018: native observation of the body blends a map draws (multiply, constant alpha, wading). For each kind
// the map has, one unscaled body (not a wall, so no wall fade) is read twice: with the body left out (the colour
// beneath) and drawn. An opaque source pixel that nothing else covers and whose blend differs from both inputs must be
// the original's blend of the two within 3/255: multiply s·d/255, constant alpha and wading rows d + (s − d)·a/255
// (the shader's /255 differs from the original's /256 by at most 1/255). An upright wading body's rows above the water
// line must also show the source itself where it differs from the colour beneath. Lighting is off during the map
// smoke, so every channel is neutral. The samples hold the camera (ARC-RENDER-023) and refuse a pair whose view moved.
public partial class TerrainViewerApp
{
}
