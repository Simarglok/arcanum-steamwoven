using Arcanum.TerrainViewer.Core;
using Arcanum.World;
using Godot;

namespace Arcanum.TerrainViewer;

// ARC-RENDER-032 native observation (map battery): at the smoke's window size and at 2560 × 1440 (a large display), a map
// loaded as a window (the main world map) never zooms out past its floor: the view zoomed to the ordinary smallest zoom (1/8)
// before a resize is raised to the larger window's floor by the resize itself, a zoom asked below the floor stops at it, and
// at the floor the view lies inside the window's drawn bounds with the terrain still in reduced chunks. A whole map reaches
// 1/8. The window size and the zoom shown before are restored. A Steamwoven viewer rule: the original has no zoom.
// ARC-RENDER-034: with the window's terrain overview the floor is the ordinary 1/8 too, and at that farthest zoom the view lies
// inside the overview's bounds and every corner and edge midpoint of it falls on the window's core or an overview sector (no
// empty ground), past the window on a large display; the overview's draw and the first far frame are timed.
public partial class TerrainViewerApp
{
}
